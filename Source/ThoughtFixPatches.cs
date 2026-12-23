using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using PawnEditor;
using RimWorld;
using Verse;

namespace PawnEditorUnofficialFix
{
    public static partial class UnofficialFixPatches
    {
        private static void InstallThoughtPatches(Harmony harmony)
        {
            MethodInfo getRows = AccessTools.Method(typeof(TabWorker_Needs), "GetRows", new[] { typeof(Pawn) });
            MethodInfo repairRows = typeof(UnofficialFixPatches)
                .GetMethod(nameof(RepairThoughtRows), BindingFlags.NonPublic | BindingFlags.Static);
            if (getRows == null || repairRows == null)
                throw new MissingMethodException(typeof(TabWorker_Needs).FullName, "GetRows/RepairThoughtRows");

            MethodInfo finalizeLoading = AccessTools.Method(typeof(ScribeLoader), nameof(ScribeLoader.FinalizeLoading));
            MethodInfo clearAfterLoad = typeof(UnofficialFixPatches)
                .GetMethod(nameof(ClearTableCachesAfterLoad), BindingFlags.NonPublic | BindingFlags.Static);
            if (finalizeLoading == null || clearAfterLoad == null)
                throw new MissingMethodException(typeof(ScribeLoader).FullName,
                    "FinalizeLoading/ClearTableCachesAfterLoad");

            harmony.Patch(getRows, postfix: new HarmonyMethod(repairRows));
            harmony.Patch(finalizeLoading, postfix: new HarmonyMethod(clearAfterLoad));
        }

        /// <summary>
        /// Pawn Editor's delete button lambda reads the shared static NeedsCardUtility.thoughtGroup at
        /// click time. GetRows() leaves that list containing only the final group, so every row's
        /// button really deletes the last row. After a load it can even contain the old Thought_Memory
        /// objects, producing "but it's not here" warnings and doing nothing.
        ///
        /// Rebuild each row's delete action with the exact Thought_Memory instances belonging to
        /// that row's group, captured from the same ordered group list the original GetRows used.
        /// </summary>
        private static void RepairThoughtRows(object[] __args, List<UITable<Pawn>.Row> __result)
        {
            try
            {
                if (__result == null || __result.Count == 0 || __args == null || __args.Length == 0)
                    return;
                Pawn pawn = __args[0] as Pawn;
                if (pawn?.needs?.mood?.thoughts?.memories == null) return;

                var groups = new List<Thought>();
                PawnNeedsUIUtility.GetThoughtGroupsInDisplayOrder(pawn.needs.mood, groups);

                // PawnEditor skips a group whose leading thought is not visible. Mirror that rule
                // so row positions stay aligned even when that edge case occurs.
                var rowMemories = new List<List<Thought_Memory>>(__result.Count);
                foreach (Thought group in groups)
                {
                    var groupThoughts = new List<Thought>();
                    pawn.needs.mood.thoughts.GetMoodThoughts(group, groupThoughts);
                    Thought leading = PawnNeedsUIUtility.GetLeadingThoughtInGroup(groupThoughts);
                    if (leading == null || !leading.VisibleInNeedsTab) continue;

                    rowMemories.Add(groupThoughts.OfType<Thought_Memory>().ToList());
                }

                if (rowMemories.Count != __result.Count)
                {
                    Log.WarningOnce("[Pawn Editor Unofficial Fix] Thought rows were not repaired because the " +
                                    "recomputed group count (" + rowMemories.Count + ") differs from the " +
                                    "table row count (" + __result.Count + ").", 0x54480001);
                    return;
                }

                for (int i = 0; i < __result.Count; i++)
                {
                    List<Thought_Memory> memories = rowMemories[i];
                    if (memories.Count == 0) continue;

                    List<UITable<Pawn>.Row.Item> items = __result[i].Items;
                    if (items.Count <= 5) continue;

                    // Index 5 is the Delete column in TabWorker_Needs.GetHeadings().
                    Action deleteAction = delegate
                    {
                        try
                        {
                            List<Thought_Memory> current = pawn.needs?.mood?.thoughts?.memories?.Memories;
                            if (current != null)
                            {
                                // RemoveMemory only removes the object and logs a warning when it
                                // is already gone. Direct removal avoids resurrecting the old
                                // "but it's not here" warning when an unrelated tick/UI change
                                // expires a memory before the click is processed.
                                foreach (Thought_Memory memory in memories) current.Remove(memory);
                            }
                        }
                        catch (Exception ex)
                        {
                            Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to remove Thought group: " + ex,
                                0x54480002);
                        }

                        TabWorker_Table<Pawn>.ClearCacheFor<TabWorker_Needs>();
                    };

                    // UITable<T>.Row.Item's icon constructor exposes UnityEngine types in its
                    // signature. Construct it through reflection so this mod does not need to
                    // compile against or ship any Unity assemblies.
                    Type itemType = items[5].GetType();
                    ConstructorInfo deleteCtor = itemType
                        .GetConstructors(BindingFlags.Instance | BindingFlags.Public)
                        .FirstOrDefault(ctor =>
                        {
                            ParameterInfo[] parameters = ctor.GetParameters();
                            return parameters.Length == 3 &&
                                   parameters[1].ParameterType == typeof(Action);
                        });
                    Type texButtonType = typeof(Pawn).Assembly.GetType("Verse.TexButton", true);
                    FieldInfo deleteIconField = texButtonType.GetField("Delete", BindingFlags.Public | BindingFlags.Static);
                    if (deleteCtor == null || deleteIconField == null)
                    {
                        Log.WarningOnce("[Pawn Editor Unofficial Fix] Could not locate UITable row delete " +
                                        "constructor or TexButton.Delete; Thought rows left unchanged.",
                            0x54480005);
                        return;
                    }

                    object deleteIcon = deleteIconField.GetValue(null);
                    object rebuiltItem = deleteCtor.Invoke(new[] { deleteIcon, (object)deleteAction, null });
                    items[5] = (UITable<Pawn>.Row.Item)rebuiltItem;
                }
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to repair Thought rows: " + ex, 0x54480003);
            }
        }

        /// <summary>
        /// LoadItem() overwrites the selected Pawn in place. UITable only invalidates when the
        /// target's GetHashCode changes, which it does not for the same Pawn instance. Clear all
        /// initialized PawnEditor tables after Pawn Editor finishes loading a file, so Thoughts
        /// (and other tab contents) reflect the loaded state on the next frame without switching
        /// Pawns first.
        /// </summary>
        private static void ClearTableCachesAfterLoad()
        {
            try
            {
                if (!(currentlyWorkingField.GetValue(null) is bool working) || !working) return;
                TabWorker<Pawn>.Notify_OpenedDialog();
                TabWorker_Gear.ClearCaches();
                // A load also changes the selected Pawn in place, so the Animal/Mech tab's numeric
                // buffer from before the load is stale even though the Pawn reference is unchanged.
                ClearAnimalMechAgeBuffers();
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to clear Pawn Editor table caches after load: " + ex,
                    0x54480004);
            }
        }
    }
}
