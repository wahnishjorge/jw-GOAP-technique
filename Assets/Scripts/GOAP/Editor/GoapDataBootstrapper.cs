using System.Collections.Generic;
using GoapSystem.Data;
using UnityEditor;
using UnityEngine;

namespace GoapSystem
{
    // One-click setup: (re)creates the NPC profile's default belief/action/goal/strategy set as
    // GOAP Data ScriptableObject assets, then wires them onto every GoapAgent in the open scene.
    // It started as the set that used to be hard-coded in GoapAgent.SetupBeliefs()/SetupActions()/
    // SetupGoals(), and now matches the NPC demo's current design (Work, Break Area, Sleep at Home,
    // Sleepiness). Keep it in sync when you tune those assets: re-running it writes these values.
    //
    // This exists purely to save you from clicking through ~35 "Create > GOAP > ..." menu items
    // by hand and dragging references between them. It uses Unity's own SerializedObject API to
    // set every field, so the results are just as valid as if you'd filled them in by hand in the
    // Inspector — nothing here bypasses Unity's normal asset serialization.
    //
    // Safe to run more than once: it looks for existing assets by name/type before creating new
    // ones, so re-running won't duplicate assets. It resets the fields of the assets it defines,
    // merges them into the "NPC" Profile's lists (keeping any other entries), and reassigns every
    // scene GoapAgent's Profile field to it.
    public static class GoapDataBootstrapper
    {
        const string RootFolder = "Assets/GOAP";
        const string BeliefsFolder = RootFolder + "/Beliefs";
        const string StrategiesFolder = RootFolder + "/Strategies";
        const string ActionsFolder = RootFolder + "/Actions";
        const string GoalsFolder = RootFolder + "/Goals";
        const string ProfilesFolder = RootFolder + "/Profiles";
        const string DefaultProfileName = "NPC";
        const string NpcProfileFolder = ProfilesFolder + "/" + DefaultProfileName;
        const string NpcGoalsFolder = NpcProfileFolder + "/Goals";

        [MenuItem("GOAP/Generate Default Agent Data (Beliefs, Actions, Goals)")]
        public static void Generate()
        {
            EnsureFolders();

            var beliefs = CreateBeliefs();
            var strategies = CreateStrategies();
            var actions = CreateActions(beliefs, strategies);
            var goals = CreateGoals(beliefs);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            int agentsWired = WireSceneAgents(beliefs, actions, goals);

            Debug.Log($"[GoapDataBootstrapper] Created/updated {beliefs.Count} belief, {strategies.Count} strategy, " +
                $"{actions.Count} action and {goals.Count} goal assets under {RootFolder}, grouped into the '{DefaultProfileName}' " +
                $"Profile ({ProfilesFolder}/{DefaultProfileName}.asset). Wired {agentsWired} GoapAgent(s) in the open scene to that " +
                "Profile. Remember to save the scene.");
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
            if (!AssetDatabase.IsValidFolder(NpcProfileFolder))
                AssetDatabase.CreateFolder(ProfilesFolder, DefaultProfileName);
            if (!AssetDatabase.IsValidFolder(NpcGoalsFolder))
                AssetDatabase.CreateFolder(NpcProfileFolder, "Goals");
        }

        static T CreateOrLoad<T>(string folder, string assetName) where T : ScriptableObject
        {
            string path = $"{folder}/{assetName}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) return existing;

            var instance = ScriptableObject.CreateInstance<T>();
            instance.name = assetName;
            AssetDatabase.CreateAsset(instance, path);
            return instance;
        }

        static void SetString(ScriptableObject so, string field, string value)
        {
            var serialized = new SerializedObject(so);
            serialized.FindProperty(field).stringValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetBool(ScriptableObject so, string field, bool value)
        {
            var serialized = new SerializedObject(so);
            serialized.FindProperty(field).boolValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetFloat(ScriptableObject so, string field, float value)
        {
            var serialized = new SerializedObject(so);
            serialized.FindProperty(field).floatValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetEnum(ScriptableObject so, string field, int enumIndex)
        {
            var serialized = new SerializedObject(so);
            serialized.FindProperty(field).enumValueIndex = enumIndex;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetObjectRef(ScriptableObject so, string field, Object value)
        {
            var serialized = new SerializedObject(so);
            serialized.FindProperty(field).objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetObjectList(ScriptableObject so, string field, IReadOnlyList<Object> values)
        {
            var serialized = new SerializedObject(so);
            var prop = serialized.FindProperty(field);
            prop.ClearArray();
            for (int i = 0; i < values.Count; i++)
            {
                prop.InsertArrayElementAtIndex(i);
                prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---- Beliefs -------------------------------------------------------------------------

        static Dictionary<string, BeliefDefinition> CreateBeliefs()
        {
            var map = new Dictionary<string, BeliefDefinition>();

            BeliefDefinition Constant(string name, bool value, bool combatOnly = false)
            {
                var asset = CreateOrLoad<ConstantBeliefDefinition>(BeliefsFolder, name);
                SetString(asset, "beliefName", name);
                SetBool(asset, "value", value);
                SetBool(asset, "combatOnly", combatOnly);
                return asset;
            }

            BeliefDefinition NavPath(string name, bool expectedHasPath)
            {
                var asset = CreateOrLoad<NavMeshPathBeliefDefinition>(BeliefsFolder, name);
                SetString(asset, "beliefName", name);
                SetBool(asset, "expectedHasPath", expectedHasPath);
                return asset;
            }

            BeliefDefinition Stat(string name, GoapStat stat, GoapComparison comparison, float threshold)
            {
                var asset = CreateOrLoad<StatThresholdBeliefDefinition>(BeliefsFolder, name);
                SetString(asset, "beliefName", name);
                SetEnum(asset, "stat", (int)stat);
                SetEnum(asset, "comparison", (int)comparison);
                SetFloat(asset, "threshold", threshold);
                return asset;
            }

            BeliefDefinition Location(string name, GoapAgent.LocationSlot slot, float range = 3f)
            {
                var asset = CreateOrLoad<LocationBeliefDefinition>(BeliefsFolder, name);
                SetString(asset, "beliefName", name);
                SetEnum(asset, "slot", (int)slot);
                SetFloat(asset, "range", range);
                return asset;
            }

            BeliefDefinition SensorBelief(string name, GoapAgent.SensorSlot slot, bool combatOnly = true)
            {
                var asset = CreateOrLoad<SensorBeliefDefinition>(BeliefsFolder, name);
                SetString(asset, "beliefName", name);
                SetEnum(asset, "slot", (int)slot);
                SetBool(asset, "combatOnly", combatOnly);
                return asset;
            }

            map["Nothing"] = Constant("Nothing", false);
            map["AgentIdle"] = NavPath("AgentIdle", expectedHasPath: false);
            map["AgentMoving"] = NavPath("AgentMoving", expectedHasPath: true);
            map["AgentHealthLow"] = Stat("AgentHealthLow", GoapStat.Health, GoapComparison.LessThan, 30);
            map["AgentIsHealthy"] = Stat("AgentIsHealthy", GoapStat.Health, GoapComparison.GreaterOrEqual, 50);
            map["AgentStaminaLow"] = Stat("AgentStaminaLow", GoapStat.Stamina, GoapComparison.LessThan, 10);
            map["AgentIsRested"] = Stat("AgentIsRested", GoapStat.Stamina, GoapComparison.GreaterOrEqual, 50);
            map["AgentWellSlept"] = Stat("AgentWellSlept", GoapStat.Sleepiness, GoapComparison.LessThan, 75);
            map["AgentAtWorkPlace"] = Location("AgentAtWorkPlace", GoapAgent.LocationSlot.WorkPlace);
            // Wide on purpose: breaks are allowed anywhere around work, not just on the work spot.
            map["AgentNearWorkPlace"] = Location("AgentNearWorkPlace", GoapAgent.LocationSlot.WorkPlace, range: 10f);
            // These three gate stat regeneration, so they must match GoapAgent.StatRegenRange (1.5m):
            // wider, and the planner would think the agent had arrived while its stats weren't refilling.
            map["AgentAtHome"] = Location("AgentAtHome", GoapAgent.LocationSlot.Home, range: 1.5f);
            map["AgentAtRestingPosition"] = Location("AgentAtRestingPosition", GoapAgent.LocationSlot.RestingPosition, range: 1.5f);
            map["AgentAtFoodShack"] = Location("AgentAtFoodShack", GoapAgent.LocationSlot.FoodShack, range: 1.5f);
            map["PlayerInChaseRange"] = SensorBelief("PlayerInChaseRange", GoapAgent.SensorSlot.Chase);
            map["PlayerInAttackRange"] = SensorBelief("PlayerInAttackRange", GoapAgent.SensorSlot.Attack);
            map["AttackingPlayer"] = Constant("AttackingPlayer", false, combatOnly: true);

            return map;
        }

        // ---- Strategies ------------------------------------------------------------------------

        static Dictionary<string, StrategyDefinition> CreateStrategies()
        {
            var map = new Dictionary<string, StrategyDefinition>();

            StrategyDefinition Idle(string name, float duration)
            {
                var asset = CreateOrLoad<IdleStrategyDefinition>(StrategiesFolder, name);
                SetFloat(asset, "duration", duration);
                return asset;
            }

            StrategyDefinition Wander(string name, float radius)
            {
                var asset = CreateOrLoad<WanderStrategyDefinition>(StrategiesFolder, name);
                SetFloat(asset, "wanderRadius", radius);
                return asset;
            }

            StrategyDefinition MoveTo(string name, GoapAgent.LocationSlot slot)
            {
                var asset = CreateOrLoad<MoveStrategyDefinition>(StrategiesFolder, name);
                SetEnum(asset, "destinationKind", (int)MoveStrategyDefinition.DestinationKind.FixedLocation);
                SetEnum(asset, "locationSlot", (int)slot);
                return asset;
            }

            StrategyDefinition MoveToSensor(string name, GoapAgent.SensorSlot slot)
            {
                var asset = CreateOrLoad<MoveStrategyDefinition>(StrategiesFolder, name);
                SetEnum(asset, "destinationKind", (int)MoveStrategyDefinition.DestinationKind.SensorTarget);
                SetEnum(asset, "sensorSlot", (int)slot);
                return asset;
            }

            StrategyDefinition Attack(string name)
            {
                return CreateOrLoad<AttackStrategyDefinition>(StrategiesFolder, name);
            }

            map["Idle_Relax"] = Idle("Idle_Relax", 5);
            map["Wander_WanderAround"] = Wander("Wander_WanderAround", 10);
            map["Move_ToFoodShack"] = MoveTo("Move_ToFoodShack", GoapAgent.LocationSlot.FoodShack);
            map["Idle_Eat"] = Idle("Idle_Eat", 5); // Placeholder — see the Eat ActionDefinition's tooltip.
            map["Move_ToWorkPlace"] = MoveTo("Move_ToWorkPlace", GoapAgent.LocationSlot.WorkPlace);
            map["Move_ToHome"] = MoveTo("Move_ToHome", GoapAgent.LocationSlot.Home);
            map["Move_ToRestingPosition"] = MoveTo("Move_ToRestingPosition", GoapAgent.LocationSlot.RestingPosition);
            map["Idle_Rest"] = Idle("Idle_Rest", 5);
            map["Idle_Sleep"] = Idle("Idle_Sleep", 8);
            map["Move_ChasePlayer"] = MoveToSensor("Move_ChasePlayer", GoapAgent.SensorSlot.Chase);
            map["Attack_AttackPlayer"] = Attack("Attack_AttackPlayer");

            return map;
        }

        // ---- Actions -----------------------------------------------------------------------------

        static List<ActionDefinition> CreateActions(Dictionary<string, BeliefDefinition> b, Dictionary<string, StrategyDefinition> s)
        {
            var list = new List<ActionDefinition>();

            // `name` is the asset's file name; `displayName` (what the node editor, HUD and logs
            // show) defaults to it but can differ for assets that were renamed after creation.
            ActionDefinition Action(string name, StrategyDefinition strategy, float cost,
                BeliefDefinition[] preconditions, BeliefDefinition[] effects, bool combatOnly = false,
                string displayName = null)
            {
                var asset = CreateOrLoad<ActionDefinition>(ActionsFolder, name);
                SetString(asset, "actionName", displayName ?? name);
                SetFloat(asset, "cost", cost);
                SetObjectRef(asset, "strategy", strategy);
                SetObjectList(asset, "preconditions", preconditions);
                SetObjectList(asset, "effects", effects);
                SetBool(asset, "combatOnly", combatOnly);
                list.Add(asset);
                return asset;
            }

            Action("Relax", s["Idle_Relax"], 1, new BeliefDefinition[0], new[] { b["Nothing"] });

            Action("Wander Around", s["Wander_WanderAround"], 1, new BeliefDefinition[0], new[] { b["AgentMoving"] });

            Action("MoveToEatingPosition", s["Move_ToFoodShack"], 1, new BeliefDefinition[0], new[] { b["AgentAtFoodShack"] });

            Action("Eat", s["Idle_Eat"], 1, new[] { b["AgentAtFoodShack"] }, new[] { b["AgentIsHealthy"] });

            Action("MoveToWorkPlace", s["Move_ToWorkPlace"], 1, new BeliefDefinition[0], new[] { b["AgentAtWorkPlace"] });

            Action("MoveToHome", s["Move_ToHome"], 1, new BeliefDefinition[0], new[] { b["AgentAtHome"] });

            // Quick stamina break at the Break Area next to work. Only possible while near work, and
            // cheaper than going home (2 vs 3), so the agent keeps working instead of leaving.
            Action("MoveFromWorkPlaceToRestArea", s["Move_ToRestingPosition"], 1,
                new[] { b["AgentNearWorkPlace"] }, new[] { b["AgentAtRestingPosition"] }, displayName: "MoveToBreakArea");

            Action("Rest", s["Idle_Rest"], 1, new[] { b["AgentAtRestingPosition"] }, new[] { b["AgentIsRested"] },
                displayName: "TakeBreak");

            // The only thing that clears Sleepiness, so breaks can't replace going home forever.
            Action("Sleep", s["Idle_Sleep"], 2, new[] { b["AgentAtHome"] }, new[] { b["AgentIsRested"], b["AgentWellSlept"] });

            Action("ChasePlayer", s["Move_ChasePlayer"], 1,
                new[] { b["PlayerInChaseRange"] }, new[] { b["PlayerInAttackRange"] }, combatOnly: true);

            Action("AttackPlayer", s["Attack_AttackPlayer"], 1,
                new[] { b["PlayerInAttackRange"] }, new[] { b["AttackingPlayer"] }, combatOnly: true);

            return list;
        }

        // ---- Goals -------------------------------------------------------------------------------

        static List<GoalDefinition> CreateGoals(Dictionary<string, BeliefDefinition> b)
        {
            var list = new List<GoalDefinition>();

            GoalDefinition Goal(string name, float priority, BeliefDefinition[] desiredEffects, bool combatOnly = false,
                string folder = GoalsFolder)
            {
                var asset = CreateOrLoad<GoalDefinition>(folder, name);
                SetString(asset, "goalName", name);
                SetFloat(asset, "priority", priority);
                SetObjectList(asset, "desiredEffects", desiredEffects);
                SetBool(asset, "combatOnly", combatOnly);
                list.Add(asset);
                return asset;
            }

            Goal("Chill Out", 1, new[] { b["Nothing"] });
            Goal("Wander", 1, new[] { b["AgentMoving"] });
            Goal("KeepHealthUp", 2, new[] { b["AgentIsHealthy"] });
            Goal("KeepStaminaUp", 2, new[] { b["AgentIsRested"] });
            Goal("SeekAndDestroy", 3, new[] { b["AttackingPlayer"] }, combatOnly: true);

            // NPC-specific goals, created from the node editor's NPC tab, so they live in the
            // Profile's own subfolder.
            Goal("Work", 2, new[] { b["AgentAtWorkPlace"] }, folder: NpcGoalsFolder);
            Goal("GetSomeSleep", 2.5f, new[] { b["AgentWellSlept"] }, folder: NpcGoalsFolder);

            return list;
        }

        // ---- Wiring onto scene agents --------------------------------------------------------

        // Groups the generated beliefs/actions/goals into the default "NPC" GoapProfileDefinition
        // (creating it if it doesn't exist yet) and points every GoapAgent in the open scene at it,
        // rather than filling each agent's own legacy lists directly.
        static int WireSceneAgents(Dictionary<string, BeliefDefinition> beliefs, List<ActionDefinition> actions, List<GoalDefinition> goals)
        {
            var profile = CreateOrLoad<GoapProfileDefinition>(ProfilesFolder, DefaultProfileName);

            var profileSerialized = new SerializedObject(profile);
            AssignList(profileSerialized.FindProperty("beliefDefinitions"), new List<Object>(beliefs.Values));
            AssignList(profileSerialized.FindProperty("actionDefinitions"), new List<Object>(actions));
            AssignList(profileSerialized.FindProperty("goalDefinitions"), new List<Object>(goals));
            var nameProp = profileSerialized.FindProperty("profileName");
            if (string.IsNullOrEmpty(nameProp.stringValue))
            {
                nameProp.stringValue = DefaultProfileName;
            }
            profileSerialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(profile);

            var agents = Object.FindObjectsByType<GoapAgent>(FindObjectsSortMode.None);
            foreach (var agent in agents)
            {
                var serialized = new SerializedObject(agent);
                serialized.FindProperty("profile").objectReferenceValue = profile;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(agent);
            }

            return agents.Length;
        }

        // Puts the generated defaults first, then keeps every other (non-missing) entry the list
        // already had, so re-running the generator never drops beliefs/actions/goals that were
        // added to the Profile by hand or from the node editor (e.g. the Work goal).
        static void AssignList(SerializedProperty prop, List<Object> values)
        {
            var merged = new List<Object>(values);
            for (int i = 0; i < prop.arraySize; i++)
            {
                var existing = prop.GetArrayElementAtIndex(i).objectReferenceValue;
                if (existing != null && !merged.Contains(existing)) merged.Add(existing);
            }

            prop.ClearArray();
            for (int i = 0; i < merged.Count; i++)
            {
                prop.InsertArrayElementAtIndex(i);
                prop.GetArrayElementAtIndex(i).objectReferenceValue = merged[i];
            }
        }
    }
}
