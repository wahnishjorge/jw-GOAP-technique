using GoapSystem.Data;
using UnityEditor;
using UnityEngine;

namespace GoapSystem
{
    // One-time per-agent migration: moves the selected GoapAgent's legacy beliefDefinitions/
    // actionDefinitions/goalDefinitions lists into a new (or existing) GoapProfileDefinition
    // "Holder" asset, assigns that Profile to the agent, and clears the legacy lists — since the
    // Profile is now what actually drives the agent (see GoapAgent.ActiveBeliefDefinitions/etc.).
    //
    // Scoped to the selected GameObject rather than every agent in the scene, since different
    // agents may end up wanting different Profiles (an NPC vs. a future Enemy/Pet) rather than all
    // being merged into one.
    public static class GoapMigrateAgentToProfile
    {
        const string ProfilesFolder = "Assets/GOAP/Profiles";

        [MenuItem("GOAP/Migrate Selected Agent To Profile...")]
        public static void MigrateSelected()
        {
            var agent = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<GoapAgent>() : null;
            if (agent == null)
            {
                EditorUtility.DisplayDialog("Migrate Agent To Profile", "Select a GameObject with a GoapAgent component first.", "OK");
                return;
            }

            var agentSO = new SerializedObject(agent);
            var beliefsProp = agentSO.FindProperty("beliefDefinitions");
            var actionsProp = agentSO.FindProperty("actionDefinitions");
            var goalsProp = agentSO.FindProperty("goalDefinitions");
            var profileProp = agentSO.FindProperty("profile");

            if (beliefsProp.arraySize == 0 && actionsProp.arraySize == 0 && goalsProp.arraySize == 0)
            {
                EditorUtility.DisplayDialog("Migrate Agent To Profile", $"'{agent.name}' has no legacy belief/action/goal data to migrate.", "OK");
                return;
            }

            var existingProfile = profileProp.objectReferenceValue as GoapProfileDefinition;
            if (existingProfile != null)
            {
                bool proceed = EditorUtility.DisplayDialog("Migrate Agent To Profile",
                    $"'{agent.name}' already has a Profile assigned ('{existingProfile.ProfileName}'). Migrating again will " +
                    "overwrite that Profile's lists with this agent's current legacy data. Continue?",
                    "Continue", "Cancel");
                if (!proceed) return;
            }

            if (!AssetDatabase.IsValidFolder("Assets/GOAP"))
                AssetDatabase.CreateFolder("Assets", "GOAP");
            if (!AssetDatabase.IsValidFolder(ProfilesFolder))
                AssetDatabase.CreateFolder("Assets/GOAP", "Profiles");

            string path;
            if (existingProfile != null)
            {
                path = AssetDatabase.GetAssetPath(existingProfile);
            }
            else
            {
                path = EditorUtility.SaveFilePanelInProject("Create GOAP Profile", "NPC", "asset",
                    "Choose a name and location for this agent's new Profile asset.", ProfilesFolder);
                if (string.IsNullOrEmpty(path)) return; // user cancelled
            }

            var profile = AssetDatabase.LoadAssetAtPath<GoapProfileDefinition>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<GoapProfileDefinition>();
                AssetDatabase.CreateAsset(profile, path);
            }

            var profileSO = new SerializedObject(profile);
            CopyObjectArray(beliefsProp, profileSO.FindProperty("beliefDefinitions"));
            CopyObjectArray(actionsProp, profileSO.FindProperty("actionDefinitions"));
            CopyObjectArray(goalsProp, profileSO.FindProperty("goalDefinitions"));

            var nameProp = profileSO.FindProperty("profileName");
            if (string.IsNullOrEmpty(nameProp.stringValue))
            {
                nameProp.stringValue = System.IO.Path.GetFileNameWithoutExtension(path);
            }
            profileSO.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(profile);

            profileProp.objectReferenceValue = profile;
            beliefsProp.ClearArray();
            actionsProp.ClearArray();
            goalsProp.ClearArray();
            agentSO.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(agent);

            AssetDatabase.SaveAssets();

            Debug.Log($"[GoapMigrateAgentToProfile] '{agent.name}' now uses Profile '{profile.name}' ({path}); its legacy lists were cleared.", agent);
        }

        static void CopyObjectArray(SerializedProperty from, SerializedProperty to)
        {
            to.ClearArray();
            for (int i = 0; i < from.arraySize; i++)
            {
                var value = from.GetArrayElementAtIndex(i).objectReferenceValue;
                to.InsertArrayElementAtIndex(i);
                to.GetArrayElementAtIndex(i).objectReferenceValue = value;
            }
        }
    }
}
