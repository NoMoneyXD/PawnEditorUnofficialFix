using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using PawnEditor;
using RimWorld;
using Verse;
using EditorUI = global::PawnEditor.PawnEditor;

namespace PawnEditorUnofficialFix
{
    /// <summary>
    /// Pawn Editor's UITable&lt;T&gt; only reloads its rows when the target's GetHashCode() changes.
    /// A Pawn is usually edited in place and a Colony load overwrites the map in place, so any table
    /// whose cache is not cleared keeps showing rows built from the previous state (and buttons
    /// bound to objects that no longer exist). These patches invalidate the editor's tables when the
    /// editor opens and after a Pawn Editor file load has fully completed.
    /// </summary>
    public static partial class UnofficialFixPatches
    {
        private static FieldInfo pawnTabWorkersField;
        private static FieldInfo factionTabWorkersField;

        private static void InstallTableCachePatches(Harmony harmony)
        {
            MethodInfo pawnTabsOpened = AccessTools.Method(typeof(TabWorker<Pawn>),
                nameof(TabWorker<Pawn>.Notify_OpenedDialog));
            MethodInfo factionTabsOpened = AccessTools.Method(typeof(TabWorker<Faction>),
                nameof(TabWorker<Faction>.Notify_OpenedDialog));
            MethodInfo onPawnTabsOpened = typeof(UnofficialFixPatches)
                .GetMethod(nameof(PawnTabsOpenedPostfix), BindingFlags.NonPublic | BindingFlags.Static);
            MethodInfo onFactionTabsOpened = typeof(UnofficialFixPatches)
                .GetMethod(nameof(FactionTabsOpenedPostfix), BindingFlags.NonPublic | BindingFlags.Static);
            if (pawnTabsOpened == null || onPawnTabsOpened == null)
                throw new MissingMethodException(typeof(TabWorker<Pawn>).FullName,
                    "Notify_OpenedDialog/PawnTabsOpenedPostfix");
            if (factionTabsOpened == null || onFactionTabsOpened == null)
                throw new MissingMethodException(typeof(TabWorker<Faction>).FullName,
                    "Notify_OpenedDialog/FactionTabsOpenedPostfix");

            pawnTabWorkersField = AccessTools.Field(typeof(TabWorker<Pawn>), "tabWorkers");
            factionTabWorkersField = AccessTools.Field(typeof(TabWorker<Faction>), "tabWorkers");
            if (pawnTabWorkersField == null || pawnTabWorkersField.FieldType != typeof(List<TabWorker<Pawn>>))
                throw new MissingFieldException(typeof(TabWorker<Pawn>).FullName, "tabWorkers");
            if (factionTabWorkersField == null || factionTabWorkersField.FieldType != typeof(List<TabWorker<Faction>>))
                throw new MissingFieldException(typeof(TabWorker<Faction>).FullName, "tabWorkers");

            // Dialog_PawnEditorFiles.DoFileInteraction is where the file dialog invokes the
            // SaveLoadUtility.LoadItem lambda, so its postfix runs after the whole load finished.
            MethodInfo doFileInteraction = AccessTools.Method(typeof(Dialog_PawnEditorFiles),
                nameof(Dialog_PawnEditorFiles.DoFileInteraction), new[] { typeof(string) });
            MethodInfo onLoadCompleted = typeof(UnofficialFixPatches)
                .GetMethod(nameof(FileInteractionPostfix), BindingFlags.NonPublic | BindingFlags.Static);
            if (doFileInteraction == null || onLoadCompleted == null)
                throw new MissingMethodException(typeof(Dialog_PawnEditorFiles).FullName,
                    "DoFileInteraction/FileInteractionPostfix");

            harmony.Patch(pawnTabsOpened, postfix: new HarmonyMethod(onPawnTabsOpened));
            harmony.Patch(factionTabsOpened, postfix: new HarmonyMethod(onFactionTabsOpened));
            harmony.Patch(doFileInteraction, postfix: new HarmonyMethod(onLoadCompleted));
        }

        private static void PawnTabsOpenedPostfix()
        {
            ClearOwnedTableCaches<Pawn>(pawnTabWorkersField, "Pawn");
        }

        private static void FactionTabsOpenedPostfix()
        {
            ClearOwnedTableCaches<Faction>(factionTabWorkersField, "Faction");
        }

        /// <summary>
        /// TabWorker_Table&lt;T&gt; clears its table in Notify_Open, but the tab workers that hold
        /// UITable instances directly (Gear; Equipment &amp; Scattered Loot; Animals &amp; Mechs;
        /// Settlements) do not derive from TabWorker_Table&lt;T&gt; and never clear them when the
        /// dialog opens. Clear every UITable&lt;T&gt; held directly by each registered worker,
        /// instance or static. Tables kept inside another container (the faction overview's
        /// dictionary, rebuilt by PawnEditor.RecachePawnList) are left to their owner.
        /// </summary>
        private static void ClearOwnedTableCaches<T>(FieldInfo tabWorkersField, string tabsLabel)
        {
            try
            {
                if (!(tabWorkersField?.GetValue(null) is IEnumerable workers)) return;

                foreach (object worker in workers)
                {
                    if (worker == null) continue;

                    for (Type type = worker.GetType();
                         type != null && type != typeof(TabWorker<T>) && type != typeof(object);
                         type = type.BaseType)
                    {
                        foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Static |
                                                                   BindingFlags.Public | BindingFlags.NonPublic |
                                                                   BindingFlags.DeclaredOnly))
                        {
                            if (field.FieldType != typeof(UITable<T>)) continue;

                            // Before Initialize() creates a table the field is null and there is
                            // nothing cached to clear.
                            if (field.GetValue(field.IsStatic ? null : worker) is UITable<T> table)
                                table.ClearCache();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to clear " + tabsLabel +
                              " tab table caches: " + ex, 0x54480010);
            }
        }

        /// <summary>
        /// Runs after Dialog_PawnEditorFiles.DoFileInteraction executed the whole LoadItem lambda
        /// and closed the file dialog. That lambda finishes Scribe loading, invokes the item's
        /// OnLoad callback (for a Colony load this is Map.FinalizeLoading, which is what actually
        /// spawns the loaded Things and Pawns), restores ProgramState and calls Notify_PointsUsed.
        /// Refreshing here therefore sees the fully loaded map/pawn state, unlike a
        /// ScribeLoader.FinalizeLoading postfix, which runs before the map has spawned its Things.
        /// </summary>
        private static void FileInteractionPostfix(Dialog_PawnEditorFiles __instance)
        {
            if (!(__instance is Dialog_PawnEditorFiles_Load)) return;
            RefreshAfterLoad();
        }

        private static void RefreshAfterLoad()
        {
            try
            {
                // A load overwrites the selected Pawn in place, so the Animal/Mech tab's numeric
                // buffer from before the load is stale even though the Pawn reference is unchanged.
                ClearAnimalMechAgeBuffers();

                if (!EditorUI.Pregame)
                {
                    // The in-game Items tab's row generator reads this cached list of map Things.
                    // After a Colony load it still holds the Things from before the overwrite (now
                    // destroyed), so the next table draw would bind rows to dead Things: clicking
                    // Delete then logs "Tried to destroy already-destroyed thing" and
                    // "Tried to discard ... whose state is ...", and the starting-lists lookup
                    // logs "Thing was not found in near, far, or starting things." Rebuild it.
                    ColonyInventory.RecacheItems();
                }

                // Rebuild the left pawn list, the faction overview tables and the selected Pawn.
                // DoRecache (rather than RecachePawnList) keeps No Faction mode working.
                EditorUI.DoRecache();

                // Clear every table cache: the standard tables through Notify_Open, and the
                // directly-owned ones (Gear, Equipment/Loot, Animal/Mech, Settlements) through the
                // postfixes installed above.
                TabWorker<Pawn>.Notify_OpenedDialog();
                TabWorker<Faction>.Notify_OpenedDialog();
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to refresh Pawn Editor table caches after load: " + ex,
                    0x54480004);
            }
        }
    }
}
