using System;
using System.Reflection;
using HarmonyLib;
using PawnEditor;
using Verse;
using EditorUI = global::PawnEditor.PawnEditor;

namespace PawnEditorUnofficialFix
{
    public static partial class UnofficialFixPatches
    {
        private static FieldInfo equipmentLootThingField;

        /// <summary>
        /// TabWorker_EquipmentLoot.GetRows builds the delete button for every Equipment/Loot row
        /// (in game that is the Items tab, whose rows come from ColonyInventory). Its inline delete
        /// action:
        ///  * calls Destroy() and Discard() on the row's Thing and then only clears the UITable
        ///    caches. The in-game rows are map Things listed in ColonyInventory's snapshot list,
        ///    which is never rebuilt here, so the destroyed Thing stays in the list and the row
        ///    comes back on the next draw. Deleting it again logs "Tried to destroy
        ///    already-destroyed thing ..." and "Tried to discard ... whose state is ...";
        ///  * then looks the Thing up in StartingThingsManager's pregame lists and logs "Thing was
        ///    not found in near, far, or starting things." when it is not there. No in-game map
        ///    item is in those lists, so even a valid delete logged this error.
        ///
        /// Replace the action: ignore already-destroyed rows, only update the starting lists for
        /// things that are actually in them (pregame), and after an in-game delete rebuild
        /// ColonyInventory and clear the tables so the deleted Thing does not come back.
        /// </summary>
        private static void InstallEquipmentLootDeletePatch(Harmony harmony)
        {
            MethodInfo deleteAction = FindEquipmentLootDeleteAction(out FieldInfo thingField);
            MethodInfo prefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(EquipmentLootDeletePrefix), BindingFlags.NonPublic | BindingFlags.Static);
            if (deleteAction == null || prefix == null)
                throw new MissingMethodException(typeof(TabWorker_EquipmentLoot).FullName,
                    "GetRows delete action/EquipmentLootDeletePrefix");

            equipmentLootThingField = thingField;
            harmony.Patch(deleteAction, prefix: new HarmonyMethod(prefix));
            Log.Message("[Pawn Editor Unofficial Fix] Installed the Equipment/Loot row delete fix on " +
                        deleteAction.DeclaringType?.FullName + "." + deleteAction.Name);
        }

        /// <summary>
        /// The delete button is a zero-argument lambda declared inside GetRows, compiled onto the
        /// closure class that stores the current row's Thing. Locate it by that shape instead of
        /// hard-coding the compiler-generated class and method names.
        /// </summary>
        private static MethodInfo FindEquipmentLootDeleteAction(out FieldInfo thingField)
        {
            thingField = null;
            MethodInfo found = null;
            foreach (Type nested in typeof(TabWorker_EquipmentLoot).GetNestedTypes(
                         BindingFlags.Public | BindingFlags.NonPublic))
            {
                FieldInfo thing = nested.GetField("thing",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (thing == null || thing.FieldType != typeof(Thing)) continue;

                foreach (MethodInfo method in nested.GetMethods(BindingFlags.Instance | BindingFlags.Public |
                                                                BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (method.ReturnType != typeof(void) || method.GetParameters().Length != 0) continue;
                    if (!method.Name.StartsWith("<GetRows>", StringComparison.Ordinal)) continue;

                    if (found != null)
                        throw new AmbiguousMatchException(
                            "More than one Equipment/Loot delete action was found: " +
                            found.DeclaringType?.FullName + "." + found.Name + " and " +
                            method.DeclaringType?.FullName + "." + method.Name);

                    found = method;
                    thingField = thing;
                }
            }

            if (found == null)
                throw new MissingMethodException(
                    "Pawn Editor's Equipment/Loot delete action (zero-argument <GetRows> lambda on a " +
                    "closure with a Thing field) was not found.");
            return found;
        }

        private static bool EquipmentLootDeletePrefix(object __instance)
        {
            try
            {
                Thing thing = equipmentLootThingField?.GetValue(__instance) as Thing;
                if (thing == null) return false;

                if (!thing.Destroyed)
                {
                    thing.Destroy();
                    thing.Discard(true);
                    EditorUI.Notify_PointsUsed();
                }

                if (StartingThingsManager.GetStartingThingsNear().Contains(thing))
                    StartingThingsManager.RemoveItemFromStartingThingsNear(thing);
                else if (StartingThingsManager.GetStartingThingsFar().Contains(thing))
                    StartingThingsManager.RemoveItemFromStartingThingsFar(thing);
                else if (StartingThingsManager.GetStartingThings().Contains(thing))
                    StartingThingsManager.RemoveItemFromStartingThings(thing);
                // Not being in the starting lists is normal in game: those rows are map Things
                // from ColonyInventory, so do not log the old "Thing was not found ..." error.

                if (EditorUI.Pregame)
                    TabWorker_EquipmentLoot.ClearCaches();
                else
                    ColonyInventory.RecacheItems(); // rebuilds the item list and clears all four tables

                // The replacement above performs the whole action; never run the original lambda,
                // which would repeat Destroy/Discard and log the starting-list error.
                return false;
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to delete an Equipment/Loot row: " + ex,
                    0x54480011);
                return false;
            }
        }
    }
}
