using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using PawnEditor;
using Verse;

namespace PawnEditorUnofficialFix
{
    public static partial class UnofficialFixPatches
    {
        /// <summary>
        /// Pawn Editor's No Faction mode asks PawnEditor_PawnsFinder.GetHumanPawnsWithoutFaction()
        /// for its Pawn list. Despite its name, that method only skips ordinary animals: it also
        /// returns factionless mechanoids and any other non-humanlike Pawn whose Faction is null.
        /// Mechanoids normally have no Name (Pawn.Name is null), while the faction overview always
        /// calls pawn.Name.ToStringFull. A single factionless mechanoid therefore makes
        /// CreateLocationTables throw NullReferenceException. DoRecache then leaves
        /// needToRecacheNullFactionPawns set, so the left panel retries and throws again on every
        /// frame and the editor window cannot draw.
        ///
        /// The No Faction page is restricted to PawnCategory.Humans by the existing category fix,
        /// so make the list match that promise: only humanlike Pawns with a usable Name. A humanlike
        /// Pawn without a Name is skipped as well so no downstream table or label dereferences a
        /// null Name.
        ///
        /// CreateLocationTables is also guarded directly so an unnamed Pawn that reaches it through
        /// another path (or a sections list that is shorter than the Pawn list after another mod
        /// changed them) cannot break the refresh.
        /// </summary>
        private static void InstallNoFactionHumanListFix(Harmony harmony)
        {
            Type finderType = AccessTools.TypeByName("PawnEditor.Utils.PawnEditor_PawnsFinder");
            if (finderType == null)
                throw new TypeLoadException(
                    "PawnEditor.Utils.PawnEditor_PawnsFinder was not found in the loaded Pawn Editor assembly.");

            MethodInfo findHumanPawns = AccessTools.Method(finderType, "GetHumanPawnsWithoutFaction");
            MethodInfo filter = typeof(UnofficialFixPatches)
                .GetMethod(nameof(NoFactionHumanListPostfix), BindingFlags.NonPublic | BindingFlags.Static);
            if (findHumanPawns == null || filter == null)
                throw new MissingMethodException(finderType.FullName,
                    "GetHumanPawnsWithoutFaction/NoFactionHumanListPostfix");

            MethodInfo createLocationTables = AccessTools.Method(typeof(TabWorker_FactionOverview), "CreateLocationTables",
                new[] { typeof(List<Pawn>), typeof(List<string>) });
            MethodInfo guard = typeof(UnofficialFixPatches)
                .GetMethod(nameof(CreateLocationTablesPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            if (createLocationTables == null || guard == null)
                throw new MissingMethodException(typeof(TabWorker_FactionOverview).FullName,
                    "CreateLocationTables(List<Pawn>, List<string>)/CreateLocationTablesPrefix");

            harmony.Patch(findHumanPawns, postfix: new HarmonyMethod(filter));
            harmony.Patch(createLocationTables, prefix: new HarmonyMethod(guard));

            Log.Message("[Pawn Editor Unofficial Fix] Installed the No Faction human list filter on " +
                        finderType.FullName + ".GetHumanPawnsWithoutFaction and the unnamed-Pawn guard on " +
                        typeof(TabWorker_FactionOverview).FullName + ".CreateLocationTables");
        }

        /// <summary>
        /// Removes factionless non-humanlike Pawns (mechanoids) and unnamed Pawns from the No Faction
        /// list. Humanlike factionless Pawns with a Name are left in their original order.
        /// </summary>
        private static void NoFactionHumanListPostfix(List<Pawn> __result)
        {
            try
            {
                if (__result == null) return;

                for (int i = __result.Count - 1; i >= 0; i--)
                {
                    Pawn pawn = __result[i];
                    if (pawn == null || !pawn.RaceProps.Humanlike || pawn.Name == null)
                        __result.RemoveAt(i);
                }
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to filter the No Faction Pawn list: " + ex,
                    0x54480011);
            }
        }

        /// <summary>
        /// Harmony prefix on TabWorker_FactionOverview.CreateLocationTables. The original reads
        /// sections[i] for every Pawn and pawns[i].Name.ToStringFull, so a null sections list, a
        /// shorter sections list, a null Pawn or a Pawn with no Name throws and aborts the No Faction
        /// refresh. Only when such a value is present, replace the arguments with filtered copies
        /// whose entries still line up; otherwise leave the original arguments untouched. The
        /// original method then builds the tables exactly as before.
        /// </summary>
        private static void CreateLocationTablesPrefix(ref List<Pawn> __0, ref List<string> __1)
        {
            try
            {
                if (__0 == null) __0 = new List<Pawn>();
                if (__1 == null) __1 = new List<string>();

                bool needsRepair = false;
                for (int i = 0; i < __0.Count; i++)
                {
                    Pawn pawn = __0[i];
                    if (pawn == null || pawn.Name == null || i >= __1.Count)
                    {
                        needsRepair = true;
                        break;
                    }
                }

                if (!needsRepair) return;

                var cleanPawns = new List<Pawn>(__0.Count);
                var cleanSections = new List<string>(__0.Count);
                for (int i = 0; i < __0.Count; i++)
                {
                    Pawn pawn = __0[i];
                    if (pawn == null || pawn.Name == null) continue;

                    cleanPawns.Add(pawn);
                    cleanSections.Add(i < __1.Count ? __1[i] : null);
                }

                // The original stores pawns under sections[sectionIdx] as a dictionary key. A null
                // first section would turn the crash into an ArgumentNullException, so give the
                // first group the first real heading (or an empty heading when none exists).
                if (cleanSections.Count > 0 && cleanSections[0].NullOrEmpty())
                {
                    string heading = null;
                    for (int i = 1; i < cleanSections.Count; i++)
                    {
                        if (!cleanSections[i].NullOrEmpty())
                        {
                            heading = cleanSections[i];
                            break;
                        }
                    }

                    cleanSections[0] = heading ?? string.Empty;
                }

                __0 = cleanPawns;
                __1 = cleanSections;
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to sanitize the faction overview Pawn " +
                              "list: " + ex, 0x54480012);
            }
        }
    }
}
