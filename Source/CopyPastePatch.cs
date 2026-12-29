using System;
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
    /// Pawn Editor's gear clipboard (PawnEditor.Copy/Paste) has two bugs:
    ///   * Paste() destroys the target's inventory and then iterates &lt;into&gt;.inventory (now
    ///     empty) instead of the clipboard's inventory, so possessions are never pasted;
    ///   * the Faction Animal/Mech Animal-row Paste button clears mechTable instead of animalTable.
    ///     Even a Paste that changes gear therefore leaves the animals table showing stale rows.
    /// Also skip pasting a Pawn onto itself: the original destroys the target's apparel before
    /// reading the (same) clipboard's WornApparel, which wipes the Pawn's own gear.
    ///
    /// The clipboard only carries apparel, equipment and inventory; it does not copy traits,
    /// genes, skills or other Pawn data. That is Pawn Editor's design, not something this patch
    /// changes.
    /// </summary>
    public static partial class UnofficialFixPatches
    {
        private static FieldInfo pasteClipboardField;

        private static void InstallCopyPastePatch(Harmony harmony)
        {
            MethodInfo paste = AccessTools.Method(typeof(EditorUI), nameof(EditorUI.Paste), new[] { typeof(Pawn) });
            MethodInfo prefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(PastePrefix), BindingFlags.NonPublic | BindingFlags.Static);
            if (paste == null || prefix == null)
                throw new MissingMethodException(typeof(EditorUI).FullName, "Paste/PastePrefix");

            pasteClipboardField = AccessTools.Field(typeof(EditorUI), "clipboard");
            if (pasteClipboardField == null || pasteClipboardField.FieldType != typeof(Pawn))
                throw new MissingFieldException(typeof(EditorUI).FullName, "clipboard");

            harmony.Patch(paste, prefix: new HarmonyMethod(prefix));
            Log.Message("[Pawn Editor Unofficial Fix] Installed the Copy/Paste fix on " + typeof(EditorUI).FullName +
                        ".Paste");
        }

        private static bool PastePrefix(Pawn __0)
        {
            try
            {
                Pawn into = __0;
                Pawn clipboard = pasteClipboardField.GetValue(null) as Pawn;
                if (into == null || clipboard == null || ReferenceEquals(into, clipboard)) return false;

                if (into.apparel != null && clipboard.apparel != null)
                {
                    List<Apparel> source = new List<Apparel>(clipboard.apparel.WornApparel);
                    into.apparel.DestroyAll();
                    foreach (Apparel apparel in source)
                    {
                        into.apparel.Wear((Apparel)CloneThing(apparel), false,
                            clipboard.apparel.IsLocked(apparel));
                    }
                }

                if (into.equipment != null && clipboard.equipment != null)
                {
                    List<ThingWithComps> source = new List<ThingWithComps>(
                        clipboard.equipment.AllEquipmentListForReading);
                    into.equipment.DestroyAllEquipment();
                    foreach (ThingWithComps equipment in source)
                        into.equipment.AddEquipment((ThingWithComps)CloneThing(equipment));
                }

                if (into.inventory != null && clipboard.inventory != null)
                {
                    // Read the source (clipboard) inventory, not into.inventory after DestroyAll().
                    List<Thing> source = new List<Thing>(clipboard.inventory.innerContainer);
                    into.inventory.DestroyAll();
                    foreach (Thing thing in source)
                        into.inventory.innerContainer.TryAdd(CloneThing(thing), false);
                }

                // Paste can change the selected Pawn's gear or the list of faction Things; clear the
                // owned table caches so the Gear tab and the Animal/Mech tab show the result now.
                ClearOwnedTableCaches<Pawn>(pawnTabWorkersField, "Pawn");
                ClearOwnedTableCaches<Faction>(factionTabWorkersField, "Faction");
                return false;
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to paste Pawn Editor gear: " + ex, 0x5448001C);
                return false;
            }
        }

        /// <summary>
        /// Same clone Pawn Editor used (ThingMaker.MakeThing + hit points + PostSplitOff on each
        /// comp), factored out so the corrected inventory loop can use it too.
        /// </summary>
        private static Thing CloneThing(Thing thing)
        {
            Thing clone = ThingMaker.MakeThing(thing.def, thing.Stuff);
            clone.HitPoints = thing.HitPoints;
            if (thing is ThingWithComps source && clone is ThingWithComps target)
            {
                foreach (ThingComp comp in source.AllComps)
                    comp.PostSplitOff(target);
            }
            return clone;
        }
    }
}
