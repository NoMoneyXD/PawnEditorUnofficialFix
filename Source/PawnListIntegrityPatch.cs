using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using PawnEditor;
using Verse;

namespace PawnEditorUnofficialFix
{
    /// <summary>
    /// PawnLister keeps three parallel lists: pawns, locations and sections. Its AddPawn override
    /// appends to locations and sections before delegating to PawnListerBase.AddPawn, which skips a
    /// Pawn that is already in pawns. UpdateCache adds map Pawns, then caravan Pawns, then
    /// WorldPawns.AllPawnsAliveOrDead. Caravan members are world pawns too, so every caravan Pawn is
    /// offered twice; the duplicate appends a location and a section entry without a matching Pawn.
    /// From that point on every later location/section is shifted relative to pawns, so Colony,
    /// Caravan and World headings land on the wrong rows, and delete, reorder and teleport use the
    /// wrong location entry.
    ///
    /// Skip AddPawn entirely when the Pawn is already cached, so pawns, locations and sections stay
    /// aligned one-to-one.
    /// </summary>
    public static partial class UnofficialFixPatches
    {
        private static FieldInfo pawnListerPawnsField;

        private static void InstallPawnListIntegrityPatch(Harmony harmony)
        {
            MethodInfo addPawn = typeof(PawnLister).GetMethod("AddPawn",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                new[] { typeof(object), typeof(Pawn) }, null);
            MethodInfo prefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(PawnListerAddPawnPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            if (addPawn == null || prefix == null)
                throw new MissingMethodException(typeof(PawnLister).FullName, "AddPawn/PawnListerAddPawnPrefix");

            pawnListerPawnsField = AccessTools.Field(typeof(PawnListerBase), "pawns");
            if (pawnListerPawnsField == null || pawnListerPawnsField.FieldType != typeof(List<Pawn>))
                throw new MissingFieldException(typeof(PawnListerBase).FullName, "pawns");

            harmony.Patch(addPawn, prefix: new HarmonyMethod(prefix));
            Log.Message("[Pawn Editor Unofficial Fix] Installed the duplicate-Pawn guard on " +
                        typeof(PawnLister).FullName + ".AddPawn (keeps pawns/locations/sections aligned)");
        }

        /// <summary>
        /// Returns false when the Pawn is already in this lister's pawns list, skipping the original
        /// AddPawn before it can append orphan entries to locations and sections.
        /// </summary>
        private static bool PawnListerAddPawnPrefix(PawnLister __instance, Pawn __1)
        {
            try
            {
                if (__instance == null || __1 == null || pawnListerPawnsField == null) return true;
                if (!(pawnListerPawnsField.GetValue(__instance) is List<Pawn> pawns)) return true;
                return !pawns.Contains(__1);
            }
            catch (Exception ex)
            {
                // If reflection fails, behave like the original rather than dropping Pawns.
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to check for a duplicate Pawn in the " +
                              "editor's pawn list: " + ex, 0x5448001E);
                return true;
            }
        }
    }
}
