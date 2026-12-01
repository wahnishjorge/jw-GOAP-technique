using System;
using System.Collections.Generic;
using System.Linq;
using GoapSystem.Data;
using UnityEditor;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace GoapSystem
{
    // The GOAP data graph: shows every BeliefDefinition/ActionDefinition/GoalDefinition/
    // StrategyDefinition asset in the project. Dragging a connection here edits the underlying
    // asset's precondition/effect/desired-effect/strategy reference directly via SerializedObject
    // — the graph is a view onto the same data the Inspector lists show, not a separate copy.
    //
    // When a Profile "Holder" tab (GoapProfileDefinition) is active, the Belief/Action/Goal nodes
    // shown are filtered down to just that Profile's own lists (Strategies are global/shared, so
    // they always show regardless of which tab is active) — see ActiveProfile/SetActiveProfile.
    public class GoapGraphView : GraphView
    {
        const string RootFolder = "Assets/GOAP";
        const string BeliefsFolder = RootFolder + "/Beliefs";
        const string StrategiesFolder = RootFolder + "/Strategies";
        const string ActionsFolder = RootFolder + "/Actions";
        const string GoalsFolder = RootFolder + "/Goals";
        const string ProfilesFolder = RootFolder + "/Profiles";
        const string LayoutAssetPath = RootFolder + "/GraphLayout.asset";

        static readonly (GoapPortRole output, GoapPortRole input)[] AllowedPairs =
        {
            (GoapPortRole.BeliefValue, GoapPortRole.ActionPrecondition),
            (GoapPortRole.BeliefValue, GoapPortRole.GoalDesiredEffect),
            (GoapPortRole.ActionEffect, GoapPortRole.BeliefValue),
            (GoapPortRole.StrategyOutput, GoapPortRole.ActionStrategySlot),
        };

        public event Action<GoapNode> NodeSelected;
        public event Action NodeDeselected;

        GoapGraphLayout layoutAsset;
        GoapProfileDefinition activeProfile;
        readonly Dictionary<ScriptableObject, GoapNode> nodesByAsset = new();

        public GoapProfileDefinition ActiveProfile => activeProfile;

        public GoapGraphView()
        {
            focusable = true;
            SetupZoom(0.1f, 3f);
            this.AddManipulator(new ContentDragger());
            this.AddManipulator(new SelectionDragger());
            this.AddManipulator(new RectangleSelector());

            var grid = new GridBackground();
            Insert(0, grid);
            grid.StretchToParentSize();

            graphViewChanged = OnGraphViewChanged;
            RegisterCallback<ContextualMenuPopulateEvent>(OnBuildContextualMenu);

            try
            {
                RebuildFromProject();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        GoapGraphLayout Layout
        {
            get
            {
                if (layoutAsset != null) return layoutAsset;

                EnsureFolders();
                layoutAsset = AssetDatabase.LoadAssetAtPath<GoapGraphLayout>(LayoutAssetPath);
                if (layoutAsset == null)
                {
                    layoutAsset = ScriptableObject.CreateInstance<GoapGraphLayout>();
                    AssetDatabase.CreateAsset(layoutAsset, LayoutAssetPath);
                    AssetDatabase.SaveAssets();
                }
                return layoutAsset;
            }
        }

        static void EnsureFolders()
        {
            if (!AssetDatabase.IsValidFolder(RootFolder))
                AssetDatabase.CreateFolder("Assets", "GOAP");
            if (!AssetDatabase.IsValidFolder(BeliefsFolder))
                AssetDatabase.CreateFolder(RootFolder, "Beliefs");
            if (!AssetDatabase.IsValidFolder(StrategiesFolder))
                AssetDatabase.CreateFolder(RootFolder, "Strategies");
            if (!AssetDatabase.IsValidFolder(ActionsFolder))
                AssetDatabase.CreateFolder(RootFolder, "Actions");
            if (!AssetDatabase.IsValidFolder(GoalsFolder))
                AssetDatabase.CreateFolder(RootFolder, "Goals");
            if (!AssetDatabase.IsValidFolder(ProfilesFolder))
                AssetDatabase.CreateFolder(RootFolder, "Profiles");
        }

        // ---- Profile tabs ---------------------------------------------------------------------

        public IReadOnlyList<GoapProfileDefinition> DiscoverProfiles() => LoadAll<GoapProfileDefinition>();

        public void SetActiveProfile(GoapProfileDefinition profile)
        {
            activeProfile = profile;
            RebuildFromProject();
        }

        // ---- Port compatibility ----------------------------------------------------------------

        public override List<Port> GetCompatiblePorts(Port startPort, NodeAdapter nodeAdapter)
        {
            var result = new List<Port>();

            if (!(startPort.userData is GoapPortRole startRole)) return result;

            ports.ForEach(port =>
            {
                if (port == startPort || port.node == startPort.node) return;
                if (port.direction == startPort.direction) return;
                if (!(port.userData is GoapPortRole role)) return;

                bool ok = startPort.direction == Direction.Output
                    ? AllowedPairs.Contains((startRole, role))
                    : AllowedPairs.Contains((role, startRole));

                if (ok) result.Add(port);
            });

            return result;
        }

        // ---- Building the graph ------------------------------------------------------------------

        public void RebuildFromProject()
        {
            var toRemove = new List<GraphElement>();
            graphElements.ForEach(toRemove.Add);

            // This clear-and-rebuild is purely internal bookkeeping, not a user deleting/
            // disconnecting anything — temporarily detach graphViewChanged so DeleteElements()
            // doesn't route it through OnGraphViewChanged (which would pop a "Delete GOAP asset?"
            // confirmation per node, and — worse — strip precondition/effect/strategy references
            // from the underlying assets as if the user had disconnected them).
            graphViewChanged = null;
            DeleteElements(toRemove);
            graphViewChanged = OnGraphViewChanged;

            nodesByAsset.Clear();

            var allBeliefs = LoadAll<BeliefDefinition>();
            var allActions = LoadAll<ActionDefinition>();
            var allGoals = LoadAll<GoalDefinition>();
            // Strategies are global/shared across every Profile, so they're never filtered out.
            var strategies = LoadAll<StrategyDefinition>();

            List<BeliefDefinition> beliefs = activeProfile == null
                ? allBeliefs
                : allBeliefs.Where(b => activeProfile.BeliefDefinitions.Contains(b)).ToList();
            List<ActionDefinition> actions = activeProfile == null
                ? allActions
                : allActions.Where(a => activeProfile.ActionDefinitions.Contains(a)).ToList();
            List<GoalDefinition> goals = activeProfile == null
                ? allGoals
                : allGoals.Where(g => activeProfile.GoalDefinitions.Contains(g)).ToList();

            unsavedNodeCount = 0;
            int i = 0;
            foreach (var b in beliefs) AddNode(b, 0, i++);
            i = 0;
            foreach (var s in strategies) AddNode(s, 1, i++);
            i = 0;
            foreach (var a in actions) AddNode(a, 2, i++);
            i = 0;
            foreach (var g in goals) AddNode(g, 3, i++);

            foreach (var a in actions) WireAction(a);
            foreach (var g in goals) WireGoal(g);

            // Nothing visible has a saved position yet (first time this graph/tab is opened):
            // arrange it automatically instead of showing the plain type-per-column grid.
            if (nodesByAsset.Count > 0 && unsavedNodeCount == nodesByAsset.Count)
            {
                AutoArrange();
            }
        }

        // ---- Auto arrange ------------------------------------------------------------------------

        int unsavedNodeCount;
        int arrangeRetries;

        // Lays the visible nodes out as left-to-right plan chains ending in the goal column (see
        // GoapGraphAutoLayout) and saves the result to the layout asset. Node sizes are only known
        // after UI Toolkit has laid the nodes out, so this waits a few frames if they aren't ready.
        public void AutoArrange()
        {
            var visible = nodesByAsset.Values.ToList();
            if (visible.Count == 0) return;

            if (!visible.All(GoapGraphAutoLayout.HasValidSize) && arrangeRetries < 20)
            {
                arrangeRetries++;
                schedule.Execute(AutoArrange).StartingIn(16);
                return;
            }
            arrangeRetries = 0;

            var positions = GoapGraphAutoLayout.Compute(visible, edges.ToList());
            foreach (var pair in positions)
            {
                var node = pair.Key;
                var rect = node.GetPosition();
                node.SetPosition(new Rect(pair.Value, rect.size));
                Layout.SetPosition(GuidOf(node.Asset), pair.Value);
            }
            EditorUtility.SetDirty(Layout);

            schedule.Execute(() => FrameAll());
        }

        static List<T> LoadAll<T>() where T : ScriptableObject
        {
            return AssetDatabase.FindAssets($"t:{typeof(T).Name}")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<T>)
                .Where(a => a != null)
                .ToList();
        }

        void AddNode(ScriptableObject asset, int column, int indexInColumn)
        {
            var node = new GoapNode(asset);
            node.Selected += n => NodeSelected?.Invoke(n);
            node.Deselected += n => NodeDeselected?.Invoke();

            // Belief/Action/Goal nodes get a "Remove from '<profile>'" entry when a Profile tab is
            // active, so an asset can be pulled out of that Profile's membership without deleting
            // the underlying asset itself. Strategies aren't Profile-scoped, so they don't get one.
            if (node.Category != GoapNodeCategory.Strategy)
            {
                node.RegisterCallback<ContextualMenuPopulateEvent>(evt => OnNodeContextMenu(node, evt));
            }

            string guid = GuidOf(asset);
            bool hasSaved = Layout.TryGetPosition(guid, out var saved);
            if (!hasSaved) unsavedNodeCount++;
            Vector2 pos = hasSaved ? saved : new Vector2(column * 320, indexInColumn * 160);

            node.SetPosition(new Rect(pos, Vector2.zero));
            AddElement(node);
            nodesByAsset[asset] = node;
        }

        static string GuidOf(Object asset)
        {
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long _);
            return guid;
        }

        void WireAction(ActionDefinition action)
        {
            if (!nodesByAsset.TryGetValue(action, out var actionNode)) return;

            foreach (var belief in action.Preconditions)
            {
                if (belief != null && nodesByAsset.TryGetValue(belief, out var beliefNode))
                    Connect(beliefNode.BeliefOut, actionNode.Preconditions);
            }
            foreach (var belief in action.Effects)
            {
                if (belief != null && nodesByAsset.TryGetValue(belief, out var beliefNode))
                    Connect(actionNode.Effects, beliefNode.BeliefIn);
            }
            if (action.Strategy != null && nodesByAsset.TryGetValue(action.Strategy, out var strategyNode))
            {
                Connect(strategyNode.StrategyOut, actionNode.StrategySlot);
            }
        }

        void WireGoal(GoalDefinition goal)
        {
            if (!nodesByAsset.TryGetValue(goal, out var goalNode)) return;

            foreach (var belief in goal.DesiredEffects)
            {
                if (belief != null && nodesByAsset.TryGetValue(belief, out var beliefNode))
                    Connect(beliefNode.BeliefOut, goalNode.DesiredEffects);
            }
        }

        void Connect(Port output, Port input)
        {
            if (output == null || input == null) return;
            var edge = new Edge { output = output, input = input };
            output.Connect(edge);
            input.Connect(edge);
            AddElement(edge);
        }

        GraphViewChange OnGraphViewChanged(GraphViewChange change)
        {
            if (change.edgesToCreate != null)
            {
                foreach (var edge in change.edgesToCreate)
                {
                    ApplyEdge(edge, true);
                }
            }

            if (change.elementsToRemove != null)
            {
                foreach (var edge in change.elementsToRemove.OfType<Edge>().ToList())
                {
                    ApplyEdge(edge, false);
                }

                var keep = new List<GoapNode>();
                foreach (var node in change.elementsToRemove.OfType<GoapNode>().ToList())
                {
                    if (ConfirmAndDeleteAsset(node))
                    {
                        nodesByAsset.Remove(node.Asset);
                        Layout.Remove(GuidOf(node.Asset));
                    }
                    else
                    {
                        keep.Add(node);
                    }
                }
                foreach (var node in keep)
                {
                    change.elementsToRemove.Remove(node);
                }
            }

            if (change.movedElements != null)
            {
                foreach (var element in change.movedElements)
                {
                    if (element is GoapNode node)
                    {
                        Layout.SetPosition(GuidOf(node.Asset), node.GetPosition().position);
                    }
                }
                EditorUtility.SetDirty(Layout);
            }

            return change;
        }

        void ApplyEdge(Edge edge, bool add)
        {
            if (edge.output == null || edge.input == null) return;
            if (!(edge.output.userData is GoapPortRole outRole)) return;
            if (!(edge.input.userData is GoapPortRole inRole)) return;
            if (!(edge.output.node is GoapNode outNode)) return;
            if (!(edge.input.node is GoapNode inNode)) return;

            if (outRole == GoapPortRole.BeliefValue && inRole == GoapPortRole.ActionPrecondition)
            {
                ModifyObjectListField((ActionDefinition)inNode.Asset, "preconditions", (BeliefDefinition)outNode.Asset, add);
            }
            else if (outRole == GoapPortRole.BeliefValue && inRole == GoapPortRole.GoalDesiredEffect)
            {
                ModifyObjectListField((GoalDefinition)inNode.Asset, "desiredEffects", (BeliefDefinition)outNode.Asset, add);
            }
            else if (outRole == GoapPortRole.ActionEffect && inRole == GoapPortRole.BeliefValue)
            {
                ModifyObjectListField((ActionDefinition)outNode.Asset, "effects", (BeliefDefinition)inNode.Asset, add);
            }
            else if (outRole == GoapPortRole.StrategyOutput && inRole == GoapPortRole.ActionStrategySlot)
            {
                var so = new SerializedObject(inNode.Asset);
                so.FindProperty("strategy").objectReferenceValue = add ? outNode.Asset : null;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(inNode.Asset);
            }
        }

        // Adds/removes `value` from the Object-reference array field `fieldName` on `owner`. Used
        // both for wiring (preconditions/effects/desiredEffects) and for Profile membership
        // (beliefDefinitions/actionDefinitions/goalDefinitions on a GoapProfileDefinition).
        static void ModifyObjectListField(ScriptableObject owner, string fieldName, Object value, bool add)
        {
            var so = new SerializedObject(owner);
            var prop = so.FindProperty(fieldName);

            if (add)
            {
                bool alreadyPresent = false;
                for (int i = 0; i < prop.arraySize; i++)
                {
                    if (prop.GetArrayElementAtIndex(i).objectReferenceValue == value)
                    {
                        alreadyPresent = true;
                        break;
                    }
                }

                if (!alreadyPresent)
                {
                    int index = prop.arraySize;
                    prop.InsertArrayElementAtIndex(index);
                    prop.GetArrayElementAtIndex(index).objectReferenceValue = value;
                }
            }
            else
            {
                for (int i = 0; i < prop.arraySize; i++)
                {
                    var element = prop.GetArrayElementAtIndex(i);
                    if (element.objectReferenceValue == value)
                    {
                        // SerializedProperty quirk: deleting an object-reference array element only
                        // nulls it out the first time; null it explicitly, then delete the now-null
                        // slot to actually shrink the array in this one edit.
                        element.objectReferenceValue = null;
                        prop.DeleteArrayElementAtIndex(i);
                        break;
                    }
                }
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(owner);
        }

        bool ConfirmAndDeleteAsset(GoapNode node)
        {
            string path = AssetDatabase.GetAssetPath(node.Asset);
            bool ok = EditorUtility.DisplayDialog(
                "Delete GOAP asset?",
                $"Delete '{node.title}' ({path})?\n\nAny action/goal/profile still referencing it will be left with a missing " +
                "reference (GoapAgent logs a warning for this rather than crashing, but you should reconnect or " +
                "remove those references afterwards).",
                "Delete Asset",
                "Cancel");

            if (ok)
            {
                AssetDatabase.DeleteAsset(path);
            }
            return ok;
        }

        // ---- Creating new assets ----------------------------------------------------------------

        public void CreateNode<T>(string sharedFolder, Vector2 position) where T : ScriptableObject
        {
            EnsureFolders();

            string folder = sharedFolder;
            bool profileOwned = false;
            if (activeProfile != null && TryGetProfileSubfolderName<T>(out string subfolderName))
            {
                folder = EnsureProfileSubfolder(activeProfile, subfolderName);
                profileOwned = true;
            }

            string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/New {typeof(T).Name}.asset");
            var instance = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(instance, path);
            AssetDatabase.SaveAssets();

            if (profileOwned)
            {
                AddToActiveProfile(instance);
            }

            int column = instance is BeliefDefinition ? 0
                : instance is StrategyDefinition ? 1
                : instance is ActionDefinition ? 2
                : instance is GoalDefinition ? 3
                : 0;

            AddNode(instance, column, 0);
            Layout.SetPosition(GuidOf(instance), position);
            EditorUtility.SetDirty(Layout);
        }

        // Beliefs/Actions/Goals get their own subfolder per Profile when created while that
        // Profile's tab is active (Assets/GOAP/Profiles/<ProfileName>/Beliefs|Actions|Goals).
        // Strategies are global/shared, so they always go to the flat StrategiesFolder instead.
        static bool TryGetProfileSubfolderName<T>(out string subfolderName) where T : ScriptableObject
        {
            if (typeof(BeliefDefinition).IsAssignableFrom(typeof(T))) { subfolderName = "Beliefs"; return true; }
            if (typeof(ActionDefinition).IsAssignableFrom(typeof(T))) { subfolderName = "Actions"; return true; }
            if (typeof(GoalDefinition).IsAssignableFrom(typeof(T))) { subfolderName = "Goals"; return true; }
            subfolderName = null;
            return false;
        }

        static string EnsureProfileSubfolder(GoapProfileDefinition profile, string subfolderName)
        {
            string profileFolder = $"{ProfilesFolder}/{profile.name}";
            if (!AssetDatabase.IsValidFolder(profileFolder))
            {
                AssetDatabase.CreateFolder(ProfilesFolder, profile.name);
            }

            string subfolder = $"{profileFolder}/{subfolderName}";
            if (!AssetDatabase.IsValidFolder(subfolder))
            {
                AssetDatabase.CreateFolder(profileFolder, subfolderName);
            }

            return subfolder;
        }

        void AddToActiveProfile(ScriptableObject asset)
        {
            string fieldName = ProfileListFieldFor(asset);
            if (fieldName == null) return;

            ModifyObjectListField(activeProfile, fieldName, asset, add: true);
        }

        void RemoveFromActiveProfile(ScriptableObject asset)
        {
            string fieldName = ProfileListFieldFor(asset);
            if (fieldName == null) return;

            ModifyObjectListField(activeProfile, fieldName, asset, add: false);
        }

        // Which GoapProfileDefinition list field a given asset's type belongs in, or null if that
        // type isn't Profile-scoped (e.g. a StrategyDefinition, which is global/shared instead).
        static string ProfileListFieldFor(ScriptableObject asset)
        {
            if (asset is BeliefDefinition) return "beliefDefinitions";
            if (asset is ActionDefinition) return "actionDefinitions";
            if (asset is GoalDefinition) return "goalDefinitions";
            return null;
        }

        // ---- Context menus ----------------------------------------------------------------------

        void OnNodeContextMenu(GoapNode node, ContextualMenuPopulateEvent evt)
        {
            if (activeProfile == null) return;

            evt.menu.AppendAction($"Remove from '{activeProfile.ProfileName}'", _ =>
            {
                RemoveFromActiveProfile(node.Asset);
                RebuildFromProject();
            });
        }

        void OnBuildContextualMenu(ContextualMenuPopulateEvent evt)
        {
            Vector2 mousePos = this.ChangeCoordinatesTo(contentViewContainer, evt.localMousePosition);

            evt.menu.AppendAction("Create Belief/Constant", _ => CreateNode<ConstantBeliefDefinition>(BeliefsFolder, mousePos));
            evt.menu.AppendAction("Create Belief/Stat Threshold", _ => CreateNode<StatThresholdBeliefDefinition>(BeliefsFolder, mousePos));
            evt.menu.AppendAction("Create Belief/NavMesh Path", _ => CreateNode<NavMeshPathBeliefDefinition>(BeliefsFolder, mousePos));
            evt.menu.AppendAction("Create Belief/Location", _ => CreateNode<LocationBeliefDefinition>(BeliefsFolder, mousePos));
            evt.menu.AppendAction("Create Belief/Sensor", _ => CreateNode<SensorBeliefDefinition>(BeliefsFolder, mousePos));

            evt.menu.AppendAction("Create Strategy/Idle", _ => CreateNode<IdleStrategyDefinition>(StrategiesFolder, mousePos));
            evt.menu.AppendAction("Create Strategy/Wander", _ => CreateNode<WanderStrategyDefinition>(StrategiesFolder, mousePos));
            evt.menu.AppendAction("Create Strategy/Move", _ => CreateNode<MoveStrategyDefinition>(StrategiesFolder, mousePos));
            evt.menu.AppendAction("Create Strategy/Attack", _ => CreateNode<AttackStrategyDefinition>(StrategiesFolder, mousePos));

            evt.menu.AppendAction("Create Action", _ => CreateNode<ActionDefinition>(ActionsFolder, mousePos));
            evt.menu.AppendAction("Create Goal", _ => CreateNode<GoalDefinition>(GoalsFolder, mousePos));

            evt.menu.AppendSeparator();
            evt.menu.AppendAction("Auto Arrange", _ => AutoArrange());
            evt.menu.AppendAction("Refresh Graph", _ => RebuildFromProject());
        }
    }
}
