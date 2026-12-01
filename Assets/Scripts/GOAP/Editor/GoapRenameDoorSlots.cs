using GoapSystem.Data;
using UnityEditor;
using UnityEngine;

namespace GoapSystem
{
    // One-time migration: GoapAgent.LocationSlot.DoorOne/DoorTwo were renamed to WorkPlace/Home
    // (the enum's underlying int values are unchanged, so nothing already wired up breaks), but the
    // GOAP Data assets that were already generated under Assets/GOAP still carry the old "DoorOne"/
    // "DoorTwo" naming in both their asset file names and their beliefName/actionName fields. This
    // renames all of them to match, using Unity's own AssetDatabase.RenameAsset (which preserves the
    // asset's GUID, so every existing reference to it keeps working) rather than touching files
    // directly. Works off a plain substring replace rather than a hard-coded list of exact names, so
    // it's safe to run regardless of any small naming inconsistencies in what was actually generated.
    //
    // Safe to run more than once: assets that no longer contain "DoorOne"/"DoorTwo" are left alone.
    public static class GoapRenameDoorSlots
    {
        static readonly (string oldText, string newText)[] Replacements =
        {
            ("DoorOne", "WorkPlace"),
            ("DoorTwo", "Home"),
        };

        [MenuItem("GOAP/Migrate Door Names to WorkPlace-Home (One-Time)")]
        public static void Migrate()
        {
            int renamed = 0;

            renamed += RenameAssetsOfType<BeliefDefinition>("beliefName");
            renamed += RenameAssetsOfType<StrategyDefinition>(null);
            renamed += RenameAssetsOfType<ActionDefinition>("actionName");
            renamed += RenameAssetsOfType<GoalDefinition>("goalName");

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log(renamed > 0
                ? $"[GoapRenameDoorSlots] Renamed {renamed} asset(s) from Door One/Door Two naming to WorkPlace/Home."
                : "[GoapRenameDoorSlots] Nothing found with 'DoorOne'/'DoorTwo' in its name — already migrated, or nothing to migrate.");
        }

        // displayNameField: the serialized string field ("beliefName"/"actionName"/"goalName") that
        // holds this asset's own display name, kept in sync with the file rename. Pass null for
        // types (like StrategyDefinition) that don't have one.
        static int RenameAssetsOfType<T>(string displayNameField) where T : ScriptableObject
        {
            int count = 0;
            var guids = AssetDatabase.FindAssets($"t:{typeof(T).Name}");

            foreach (var guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset == null) continue;

                string oldName = asset.name;
                string newName = ApplyReplacements(oldName);

                if (newName != oldName)
                {
                    string error = AssetDatabase.RenameAsset(path, newName);
                    if (!string.IsNullOrEmpty(error))
                    {
                        Debug.LogWarning($"[GoapRenameDoorSlots] Could not rename '{oldName}' to '{newName}': {error}");
                    }
                    else
                    {
                        count++;
                    }
                }

                if (displayNameField != null)
                {
                    var so = new SerializedObject(asset);
                    var prop = so.FindProperty(displayNameField);
                    if (prop != null && prop.propertyType == SerializedPropertyType.String)
                    {
                        string newValue = ApplyReplacements(prop.stringValue);
                        if (newValue != prop.stringValue)
                        {
                            prop.stringValue = newValue;
                            so.ApplyModifiedPropertiesWithoutUndo();
                            EditorUtility.SetDirty(asset);
                        }
                    }
                }
            }

            return count;
        }

        static string ApplyReplacements(string text)
        {
            foreach (var (oldText, newText) in Replacements)
            {
                text = text.Replace(oldText, newText);
            }
            return text;
        }
    }
}
