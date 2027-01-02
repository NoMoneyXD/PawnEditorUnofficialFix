using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using PawnEditor;
using RimWorld;
using UnityEngine;
using Verse;
using EditorUI = global::PawnEditor.PawnEditor;

namespace PawnEditorUnofficialFix
{
    public static partial class UnofficialFixPatches
    {
        [ThreadStatic] private static Pawn traitDeferralPawn;
        [ThreadStatic] private static TraitSet traitDeferralSet;
        [ThreadStatic] private static List<DeferredTraitRemoval> deferredTraitRemovals;
        [ThreadStatic] private static bool deferredTraitPointsNotification;

        private struct DeferredTraitRemoval
        {
            public readonly Trait Trait;
            public readonly bool UnsuppressConflicts;

            public DeferredTraitRemoval(Trait trait, bool unsuppressConflicts)
            {
                Trait = trait;
                UnsuppressConflicts = unsuppressConflicts;
            }
        }

        /// <summary>
        /// Pawn Editor's Trait rows are drawn by GenUI.DrawElementStack from
        /// TabWorker_Bio_Humanlike.DoLeft. Each row's delete button calls
        /// TraitSet.RemoveTrait and PawnEditor.Notify_PointsUsed from inside that draw callback.
        /// Those calls can mutate the displayed trait collection and trigger further UI work while
        /// GenUI is still iterating, which caused ArgumentOutOfRangeException in DrawElementStack
        /// and then the unmatched BeginScrollView/EndScrollView error when DoLeft aborted before
        /// Widgets.EndScrollView.
        ///
        /// Defer only the calls made while DoLeft is drawing the same Pawn's trait set. The rows
        /// finish drawing with an unchanged trait collection, and DoLeft's finalizer applies the
        /// removal and the single points recalculation after the element stack has returned. The
        /// existing element-stack guard remains installed as a general safety net.
        /// </summary>
        private static void InstallTraitDeletionDeferralPatch(Harmony harmony)
        {
            MethodInfo doLeft = AccessTools.Method(typeof(TabWorker_Bio_Humanlike), "DoLeft",
                new[] { typeof(Rect), typeof(Pawn) });
            if (doLeft == null)
                throw new MissingMethodException(typeof(TabWorker_Bio_Humanlike).FullName, "DoLeft(Rect, Pawn)");

            MethodInfo removeTrait = AccessTools.Method(typeof(TraitSet), nameof(TraitSet.RemoveTrait),
                new[] { typeof(Trait), typeof(bool) });
            if (removeTrait == null)
                throw new MissingMethodException(typeof(TraitSet).FullName, nameof(TraitSet.RemoveTrait));

            MethodInfo notifyPoints = AccessTools.Method(typeof(EditorUI), nameof(EditorUI.Notify_PointsUsed));
            if (notifyPoints == null)
                throw new MissingMethodException(typeof(EditorUI).FullName, nameof(EditorUI.Notify_PointsUsed));

            MethodInfo doLeftPrefix = RequirePatchMethod(nameof(TraitDeferralDoLeftPrefix));
            MethodInfo doLeftFinalizer = RequirePatchMethod(nameof(TraitDeferralDoLeftFinalizer));
            MethodInfo removeTraitPrefix = RequirePatchMethod(nameof(DeferredTraitRemovePrefix));
            MethodInfo notifyPointsPrefix = RequirePatchMethod(nameof(DeferredNotifyPointsPrefix));

            harmony.Patch(removeTrait, prefix: new HarmonyMethod(removeTraitPrefix));
            harmony.Patch(notifyPoints, prefix: new HarmonyMethod(notifyPointsPrefix));
            harmony.Patch(doLeft, prefix: new HarmonyMethod(doLeftPrefix),
                finalizer: new HarmonyMethod(doLeftFinalizer));

            Log.Message("[Pawn Editor Unofficial Fix] Installed the deferred Trait-removal guard on " +
                        doLeft.DeclaringType?.FullName + "." + doLeft.Name + ", " +
                        removeTrait.DeclaringType?.FullName + "." + removeTrait.Name + " and " +
                        notifyPoints.DeclaringType?.FullName + "." + notifyPoints.Name);
        }

        private static MethodInfo RequirePatchMethod(string name)
        {
            MethodInfo method = typeof(UnofficialFixPatches)
                .GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
            if (method == null)
                throw new MissingMethodException(typeof(UnofficialFixPatches).FullName, name);
            return method;
        }

        private static void TraitDeferralDoLeftPrefix(Pawn pawn)
        {
            traitDeferralPawn = pawn;
            traitDeferralSet = pawn?.story?.traits;

            if (deferredTraitRemovals == null)
                deferredTraitRemovals = new List<DeferredTraitRemoval>();
            deferredTraitRemovals.Clear();
            deferredTraitPointsNotification = false;
        }

        private static bool DeferredTraitRemovePrefix(TraitSet __instance, Trait trait, bool unsuppressConflicts)
        {
            if (trait == null || traitDeferralSet == null || !ReferenceEquals(__instance, traitDeferralSet))
                return true;

            deferredTraitRemovals.Add(new DeferredTraitRemoval(trait, unsuppressConflicts));
            return false;
        }

        private static bool DeferredNotifyPointsPrefix()
        {
            // Only suppress the notification that immediately follows a queued remove button
            // action. Other point use inside DoLeft is not part of this deferred operation.
            if (traitDeferralSet == null || deferredTraitRemovals == null || deferredTraitRemovals.Count == 0)
                return true;

            deferredTraitPointsNotification = true;
            return false;
        }

        private static Exception TraitDeferralDoLeftFinalizer(Exception __exception)
        {
            Pawn pawn = traitDeferralPawn;
            TraitSet traits = traitDeferralSet;
            bool notifyPoints = deferredTraitPointsNotification;
            List<DeferredTraitRemoval> removals = deferredTraitRemovals;

            // Clear the guard first: the real removal and point update must use the original
            // methods, and the next DoLeft call must start from a clean state.
            traitDeferralPawn = null;
            traitDeferralSet = null;
            deferredTraitPointsNotification = false;
            if (removals != null)
            {
                var pending = removals.ToArray();
                removals.Clear();

                if (traits != null && pending.Length > 0)
                {
                    foreach (DeferredTraitRemoval removal in pending)
                    {
                        Trait trait = removal.Trait;
                        if (trait == null || !traits.allTraits.Contains(trait)) continue;
                        try
                        {
                            traits.RemoveTrait(trait, removal.UnsuppressConflicts);
                        }
                        catch (Exception ex)
                        {
                            Log.Error("[Pawn Editor Unofficial Fix] Failed to apply a deferred Trait removal: " + ex);
                        }
                    }
                    notifyPoints = true;
                }
            }

            if (notifyPoints && pawn != null)
            {
                try
                {
                    EditorUI.Notify_PointsUsed();
                }
                catch (Exception ex)
                {
                    Log.Error("[Pawn Editor Unofficial Fix] Failed to recalculate points after a deferred Trait removal: " + ex);
                }
            }

            return __exception;
        }
    }
}
