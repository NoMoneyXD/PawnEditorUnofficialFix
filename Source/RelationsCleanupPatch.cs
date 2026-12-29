using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace PawnEditorUnofficialFix
{
    /// <summary>
    /// Pawn Editor deletes a pawn by calling Pawn.Discard(), which runs
    /// Pawn_RelationsTracker.ClearAllRelations(). After a Colony load through Pawn Editor the
    /// relations can be one-sided or point at a pawn whose relations tracker is null, and vanilla
    /// TryRemoveDirectRelation() then throws NullReferenceException (list.Find() returning null,
    /// or otherPawn.relations being null). The exception escapes the delete button's confirm
    /// callback and breaks the editor window.
    ///
    /// Patch the two methods so they mirror vanilla for consistent trackers, but tolerate missing
    /// reciprocal entries and missing/null relation trackers instead of throwing.
    /// </summary>
    public static partial class UnofficialFixPatches
    {
        private static FieldInfo relationsPawnField;
        private static FieldInfo directRelationsField;
        private static FieldInfo pawnsWithDirectRelationsField;
        private static MethodInfo gainedOrLostDirectRelationMethod;
        private static MethodInfo cleanupVirtualRelationReferencesMethod;

        private static void InstallRelationsCleanupPatch(Harmony harmony)
        {
            MethodInfo tryRemove = AccessTools.Method(typeof(Pawn_RelationsTracker),
                nameof(Pawn_RelationsTracker.TryRemoveDirectRelation), new[] { typeof(PawnRelationDef), typeof(Pawn) });
            MethodInfo clearAll = AccessTools.Method(typeof(Pawn_RelationsTracker),
                nameof(Pawn_RelationsTracker.ClearAllRelations));
            MethodInfo tryRemovePrefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(TryRemoveDirectRelationPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            MethodInfo clearAllPrefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(ClearAllRelationsPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            if (tryRemove == null || tryRemovePrefix == null)
                throw new MissingMethodException(typeof(Pawn_RelationsTracker).FullName,
                    "TryRemoveDirectRelation/TryRemoveDirectRelationPrefix");
            if (clearAll == null || clearAllPrefix == null)
                throw new MissingMethodException(typeof(Pawn_RelationsTracker).FullName,
                    "ClearAllRelations/ClearAllRelationsPrefix");

            relationsPawnField = AccessTools.Field(typeof(Pawn_RelationsTracker), "pawn");
            directRelationsField = AccessTools.Field(typeof(Pawn_RelationsTracker), "directRelations");
            pawnsWithDirectRelationsField = AccessTools.Field(typeof(Pawn_RelationsTracker),
                "pawnsWithDirectRelationsWithMe");
            if (relationsPawnField == null || relationsPawnField.FieldType != typeof(Pawn))
                throw new MissingFieldException(typeof(Pawn_RelationsTracker).FullName, "pawn");
            if (directRelationsField == null || directRelationsField.FieldType != typeof(List<DirectPawnRelation>))
                throw new MissingFieldException(typeof(Pawn_RelationsTracker).FullName, "directRelations");
            if (pawnsWithDirectRelationsField == null ||
                pawnsWithDirectRelationsField.FieldType != typeof(HashSet<Pawn>))
                throw new MissingFieldException(typeof(Pawn_RelationsTracker).FullName, "pawnsWithDirectRelationsWithMe");

            gainedOrLostDirectRelationMethod = AccessTools.Method(typeof(Pawn_RelationsTracker),
                "GainedOrLostDirectRelation");
            cleanupVirtualRelationReferencesMethod = AccessTools.Method(typeof(Pawn_RelationsTracker),
                "CleanupVirtualRelationReferences");

            harmony.Patch(tryRemove, prefix: new HarmonyMethod(tryRemovePrefix));
            harmony.Patch(clearAll, prefix: new HarmonyMethod(clearAllPrefix));
            Log.Message("[Pawn Editor Unofficial Fix] Installed the null-tolerant relations cleanup on " +
                        typeof(Pawn_RelationsTracker).FullName + ".TryRemoveDirectRelation and ClearAllRelations");
        }

        private static bool TryRemoveDirectRelationPrefix(Pawn_RelationsTracker __instance, PawnRelationDef __0,
            Pawn __1, ref bool __result)
        {
            try
            {
                PawnRelationDef def = __0;
                Pawn otherPawn = __1;
                if (def == null || directRelationsField == null)
                {
                    __result = false;
                    return false;
                }

                // The original logs a warning and returns false for implied relations.
                if (def.implied) return true;

                List<DirectPawnRelation> direct = GetDirectRelations(__instance);
                if (direct == null)
                {
                    __result = false;
                    return false;
                }

                int index = FindRelation(direct, def, otherPawn);
                if (index < 0)
                {
                    // The original returns false without any side effects.
                    return true;
                }

                Pawn self = GetRelationsPawn(__instance);
                Pawn_RelationsTracker otherTracker = otherPawn?.relations;
                bool risky = otherTracker == null;
                if (!risky && def.reflexive)
                {
                    List<DirectPawnRelation> otherDirect = GetDirectRelations(otherTracker);
                    if (otherDirect == null || FindRelation(otherDirect, def, self) < 0)
                        risky = true;
                }

                if (!risky) return true;

                __result = RemoveRelationTolerantly(__instance, self, def, otherPawn, index);
                return false;
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to remove a pawn relation safely: " + ex,
                    0x54480012);
                __result = false;
                return false;
            }
        }

        private static bool ClearAllRelationsPrefix(Pawn_RelationsTracker __instance)
        {
            try
            {
                ClearAllRelationsTolerantly(__instance);
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to clear pawn relations safely: " + ex,
                    0x54480013);
            }

            // The replacement above performs the whole clear.
            return false;
        }

        private static void ClearAllRelationsTolerantly(Pawn_RelationsTracker tracker)
        {
            if (tracker == null) return;

            if (cleanupVirtualRelationReferencesMethod != null)
            {
                try
                {
                    cleanupVirtualRelationReferencesMethod.Invoke(tracker, null);
                }
                catch (Exception ex)
                {
                    Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to clean up virtual relation references: " + ex,
                        0x54480014);
                }
            }

            Pawn self = GetRelationsPawn(tracker);
            List<DirectPawnRelation> direct = GetDirectRelations(tracker);
            if (direct != null)
            {
                // Remove this pawn's own relations. Each removal also removes the reciprocal entry
                // when it exists.
                List<DirectPawnRelation> snapshot = new List<DirectPawnRelation>(direct);
                foreach (DirectPawnRelation relation in snapshot)
                {
                    if (relation == null) continue;
                    int index = FindRelation(direct, relation.def, relation.otherPawn);
                    if (index < 0) continue;
                    RemoveRelationTolerantly(tracker, self, relation.def, relation.otherPawn, index);
                }
            }

            HashSet<Pawn> pawns = GetRelationPawnSet(tracker);
            if (pawns == null) return;

            // Then remove the other side of every relation other pawns still hold to this pawn.
            List<Pawn> others = new List<Pawn>(pawns);
            foreach (Pawn other in others)
            {
                if (other == null)
                {
                    pawns.Remove(other);
                    continue;
                }

                Pawn_RelationsTracker otherTracker = other.relations;
                if (otherTracker == null)
                {
                    pawns.Remove(other);
                    continue;
                }

                List<DirectPawnRelation> otherDirect = GetDirectRelations(otherTracker);
                if (otherDirect == null)
                {
                    pawns.Remove(other);
                    continue;
                }

                List<DirectPawnRelation> otherSnapshot = new List<DirectPawnRelation>(otherDirect);
                foreach (DirectPawnRelation relation in otherSnapshot)
                {
                    if (relation == null || relation.otherPawn != self) continue;
                    int index = FindRelation(otherDirect, relation.def, self);
                    if (index < 0) continue;
                    RemoveRelationTolerantly(otherTracker, other, relation.def, self, index);
                }
            }

            pawns.RemoveWhere(p => p == null || p.relations == null);
        }

        /// <summary>
        /// Mirrors Pawn_RelationsTracker.TryRemoveDirectRelation for consistent trackers, but skips
        /// the reciprocal removal/callback when the other side is missing or has no tracker.
        /// </summary>
        private static bool RemoveRelationTolerantly(Pawn_RelationsTracker tracker, Pawn self,
            PawnRelationDef def, Pawn otherPawn, int index)
        {
            List<DirectPawnRelation> direct = GetDirectRelations(tracker);
            if (direct == null || index < 0 || index >= direct.Count) return false;

            Pawn_RelationsTracker otherTracker = otherPawn?.relations;
            if (def != null && def.reflexive && otherTracker != null)
            {
                List<DirectPawnRelation> otherDirect = GetDirectRelations(otherTracker);
                if (otherDirect != null)
                {
                    int reciprocalIndex = FindRelation(otherDirect, def, self);
                    if (reciprocalIndex >= 0)
                    {
                        DirectPawnRelation reciprocal = otherDirect[reciprocalIndex];
                        NotifyRelationRemoved(reciprocal.def, otherPawn, self);
                        otherDirect.RemoveAt(reciprocalIndex);
                    }

                    if (FindAnyRelationTo(otherDirect, self) < 0)
                    {
                        GetRelationPawnSet(tracker)?.Remove(otherPawn);
                    }
                }
            }

            if (def != null && otherPawn != null)
                NotifyRelationRemoved(def, self, otherPawn);
            direct.RemoveAt(index);

            if (otherTracker != null)
            {
                if (FindAnyRelationTo(direct, otherPawn) < 0)
                    GetRelationPawnSet(otherTracker)?.Remove(self);
                NotifyRelationsChanged(otherTracker);
            }

            NotifyRelationsChanged(tracker);
            return true;
        }

        private static void NotifyRelationRemoved(PawnRelationDef def, Pawn from, Pawn to)
        {
            if (def == null) return;
            try
            {
                def.Worker?.OnRelationRemoved(from, to);
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] A relation worker failed while removing a broken " +
                              "relation (" + def.defName + "): " + ex, 0x54480019);
            }
        }

        private static void NotifyRelationsChanged(Pawn_RelationsTracker tracker)
        {
            if (gainedOrLostDirectRelationMethod == null) return;
            try
            {
                gainedOrLostDirectRelationMethod.Invoke(tracker, null);
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to notify a relation change: " + ex, 0x5448001A);
            }
        }

        private static List<DirectPawnRelation> GetDirectRelations(Pawn_RelationsTracker tracker) =>
            tracker == null ? null : directRelationsField?.GetValue(tracker) as List<DirectPawnRelation>;

        private static HashSet<Pawn> GetRelationPawnSet(Pawn_RelationsTracker tracker) =>
            tracker == null ? null : pawnsWithDirectRelationsField?.GetValue(tracker) as HashSet<Pawn>;

        private static Pawn GetRelationsPawn(Pawn_RelationsTracker tracker) =>
            tracker == null ? null : relationsPawnField?.GetValue(tracker) as Pawn;

        private static int FindRelation(List<DirectPawnRelation> relations, PawnRelationDef def, Pawn otherPawn)
        {
            if (relations == null) return -1;
            for (int i = 0; i < relations.Count; i++)
            {
                DirectPawnRelation relation = relations[i];
                if (relation != null && relation.def == def && relation.otherPawn == otherPawn)
                    return i;
            }
            return -1;
        }

        private static int FindAnyRelationTo(List<DirectPawnRelation> relations, Pawn otherPawn)
        {
            if (relations == null) return -1;
            for (int i = 0; i < relations.Count; i++)
            {
                DirectPawnRelation relation = relations[i];
                if (relation != null && relation.otherPawn == otherPawn)
                    return i;
            }
            return -1;
        }
    }
}
