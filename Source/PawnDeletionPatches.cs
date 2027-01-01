using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using PawnEditor;
using RimWorld;
using RimWorld.Planet;
using Verse;
using EditorUI = global::PawnEditor.PawnEditor;

namespace PawnEditorUnofficialFix
{
    /// <summary>
    /// Pawn Editor's delete buttons call Pawn.Discard() (or Thing.Discard() through a Thing cast)
    /// directly. RimWorld only accepts Discard() on a Thing whose state is -2 (Destroyed), so these
    /// calls fail with warnings:
    ///   * state 0  - the pawn is still spawned on a map;
    ///   * state -1 - the pawn was despawned (or passed to the world) but never destroyed;
    ///   * state -3 - the thing was already discarded (e.g. Destroy() already discarded an item
    ///                whose ThingDef has DiscardOnDestroyed), producing "Tried to discard ...
    ///                whose state is -3." from Pawn Editor's Gear/Loot delete buttons.
    ///
    /// The patches here make the discarded states a silent no-op, and prepare Pawn Editor's pawn
    /// delete entry points the way vanilla deletes a pawn: remove it from the map/caravan/container,
    /// Destroy(Vanish) it, and remove it from WorldPawns. The caller's following Discard() then
    /// runs the normal vanilla cleanup (relations, logs, memories) once.
    /// </summary>
    public static partial class UnofficialFixPatches
    {
        private static readonly Dictionary<Type, FieldInfo> pawnDeleteClosureFields = new Dictionary<Type, FieldInfo>();

        private static void InstallDiscardGuardPatches(Harmony harmony)
        {
            MethodInfo thingDiscard = AccessTools.Method(typeof(Thing), nameof(Thing.Discard), new[] { typeof(bool) });
            MethodInfo pawnDiscard = AccessTools.Method(typeof(Pawn), nameof(Pawn.Discard), new[] { typeof(bool) });
            MethodInfo guard = typeof(UnofficialFixPatches)
                .GetMethod(nameof(DiscardAlreadyDiscardedPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            if (thingDiscard == null || pawnDiscard == null || guard == null)
                throw new MissingMethodException(typeof(Thing).FullName, "Discard/DiscardAlreadyDiscardedPrefix");

            harmony.Patch(thingDiscard, prefix: new HarmonyMethod(guard));
            harmony.Patch(pawnDiscard, prefix: new HarmonyMethod(guard));
            Log.Message("[Pawn Editor Unofficial Fix] Installed the already-discarded no-op guard on " +
                        typeof(Thing).FullName + ".Discard and " + typeof(Pawn).FullName + ".Discard");
        }

        private static void InstallPawnDeletionPreparationPatches(Harmony harmony)
        {
            MethodInfo preparePrefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(PreparePawnBeforeDeletePrefix), BindingFlags.NonPublic | BindingFlags.Static);
            MethodInfo closurePrefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(ClosurePawnDeletePrefix), BindingFlags.NonPublic | BindingFlags.Static);
            MethodInfo recachePostfix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(RefreshEditorAfterPawnDeletePostfix), BindingFlags.NonPublic | BindingFlags.Static);
            if (preparePrefix == null || closurePrefix == null || recachePostfix == null)
                throw new MissingMethodException(typeof(UnofficialFixPatches).FullName,
                    "PreparePawnBeforeDeletePrefix/ClosurePawnDeletePrefix/RefreshEditorAfterPawnDeletePostfix");

            // In-game left panel (and FactionOverview's second step) delete through PawnList.OnDelete.
            MethodInfo onDelete = AccessTools.Method(typeof(PawnLister), nameof(PawnLister.OnDelete), new[] { typeof(Pawn) });
            if (onDelete == null)
                throw new MissingMethodException(typeof(PawnLister).FullName, nameof(PawnLister.OnDelete));
            harmony.Patch(onDelete, prefix: new HarmonyMethod(preparePrefix));

            // Pregame left panel delete.
            MethodInfo deletePawn = AccessTools.Method(typeof(EditorUI), "DeletePawn",
                new[] { typeof(Pawn), typeof(List<Pawn>) });
            if (deletePawn == null)
                throw new MissingMethodException(typeof(EditorUI).FullName, "DeletePawn(Pawn, List<Pawn>)");
            harmony.Patch(deletePawn, prefix: new HarmonyMethod(preparePrefix));

            // Faction overview delete confirmation callback and the Faction Animal/Mech delete
            // callbacks call Thing.Discard() on the row's Pawn directly. Prepare the Pawn before
            // they run, then recache the editor after they removed it from their lists.
            //
            // Deliberately no recache postfix on the in-game left-panel delete lambda. That lambda
            // only calls PawnLister.OnDelete; Pawn Editor's Dialog_Confirm callback then removes the
            // row from the left list by the index it captured when the dialog was opened. Rebuilding
            // the list inside OnDelete (before the callback runs) invalidates that index: the
            // callback removes an unrelated living Pawn, shifts the Colony/World headings, or throws
            // ArgumentOutOfRangeException. The exception also leaves the confirm dialog open when
            // "Don't ask again" made Dialog_Confirm.PostOpen auto-confirm. The left list is already
            // updated by the original callback and UITable now refreshes its rows every Repaint, so
            // no recache is needed here.
            MethodInfo thingDiscard = AccessTools.Method(typeof(Thing), nameof(Thing.Discard), new[] { typeof(bool) });
            int patchedLambdas = 0;
            patchedLambdas += PatchPawnDeleteLambdas(harmony, typeof(TabWorker_FactionOverview), thingDiscard,
                closurePrefix, recachePostfix);
            patchedLambdas += PatchPawnDeleteLambdas(harmony, typeof(TabWorker_AnimalMech), thingDiscard,
                closurePrefix, recachePostfix);
            if (patchedLambdas != 3)
                throw new MissingMethodException("Pawn Editor's FactionOverview/AnimalMech delete callbacks",
                    "expected 3 delete lambdas, found " + patchedLambdas);

            Log.Message("[Pawn Editor Unofficial Fix] Installed pawn delete preparation on PawnList.OnDelete, " +
                        "EditorUI.DeletePawn, and " + patchedLambdas +
                        " FactionOverview/AnimalMech delete callbacks; the left-panel delete lambda is left " +
                        "without a post-delete recache so its pending index-based row removals stay valid");
        }

        /// <summary>
        /// Harmony prefix shared by Thing.Discard and Pawn.Discard. Discarding something that is
        /// already discarded (-3) is a no-op; the original only logs a warning and returns.
        /// </summary>
        private static bool DiscardAlreadyDiscardedPrefix(Thing __instance)
        {
            try
            {
                return __instance == null || !__instance.Discarded;
            }
            catch
            {
                return true;
            }
        }

        private static void PreparePawnBeforeDeletePrefix(Pawn __0)
        {
            try
            {
                PreparePawnForDiscard(__0);
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to prepare a Pawn for deletion: " + ex, 0x54480015);
            }
        }

        private static void ClosurePawnDeletePrefix(object __instance)
        {
            try
            {
                if (__instance == null) return;
                if (!pawnDeleteClosureFields.TryGetValue(__instance.GetType(), out FieldInfo field)) return;
                if (field.GetValue(__instance) is Pawn pawn)
                    PreparePawnForDiscard(pawn);
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to prepare a Pawn for deletion from a " +
                              "faction page: " + ex, 0x54480016);
            }
        }

        /// <summary>
        /// Postfix for the FactionOverview/AnimalMech delete callbacks. Those callbacks remove the
        /// Pawn from their own lists (and FactionOverview also from PawnList's lists) before they
        /// return, so rebuilding here is safe. Do not attach this to the in-game left-panel delete
        /// lambda: its caller still has to remove the row from PawnList's lists with an index
        /// captured before the dialog opened.
        /// </summary>
        private static void RefreshEditorAfterPawnDeletePostfix()
        {
            try
            {
                EditorUI.DoRecache();
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to refresh the editor after deleting a Pawn: " +
                              ex, 0x54480017);
            }
        }

        /// <summary>
        /// Moves a Pawn into the state vanilla Discard() accepts (Destroyed = state -2) without
        /// performing the final discard itself. This mirrors the vanilla debug "Discard" action:
        /// Destroy(Vanish) the thing, then remove it from WorldPawns. The caller's Discard() that
        /// follows completes the cleanup exactly once.
        /// </summary>
        private static void PreparePawnForDiscard(Pawn pawn)
        {
            if (pawn == null || pawn.Discarded) return;

            // A dead Pawn on a map (or in a grave/container/caravan) is held inside its Corpse.
            // Removing and destroying only the Pawn leaves that Corpse spawned with an empty
            // innerContainer. Corpse.DynamicDrawPhaseAt, Corpse.GetInspectString and the pawn
            // character tab then throw NullReferenceException every frame, and a selected corpse can
            // no longer be inspected. Keep the corpse and destroy it together with the Pawn.
            Corpse corpse = null;
            try
            {
                corpse = pawn.Corpse;
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to look up the corpse of a Pawn being " +
                              "deleted: " + ex, 0x54480020);
            }

            // A caravan member must leave the caravan before it can be destroyed/passed to the world.
            if (pawn.GetCaravan() is Caravan caravan)
            {
                try
                {
                    caravan.RemovePawn(pawn);
                }
                catch (Exception ex)
                {
                    Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to remove a Pawn from its caravan " +
                                  "before deletion: " + ex, 0x54480018);
                }
            }

            // A pawn held by a container (cryptosleep casket, transporter, etc.) is not "Spawned",
            // but Destroy/PassToWorld would otherwise leave it referenced by that owner.
            if (!pawn.Spawned && pawn.holdingOwner != null)
            {
                try
                {
                    pawn.holdingOwner.Remove(pawn);
                }
                catch (Exception ex)
                {
                    Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to remove a Pawn from its container " +
                                  "before deletion: " + ex, 0x5448001B);
                }
            }

            if (!pawn.Destroyed)
                pawn.Destroy(DestroyMode.Vanish);

            // Pawn.Destroy passes the pawn to WorldPawns. Remove it so the caller's Discard() does
            // not hit Pawn.Discard's "Tried to discard a world pawn" early return.
            if (Find.WorldPawns.Contains(pawn))
                Find.WorldPawns.RemovePawn(pawn);

            // The pawn was removed from the corpse's innerContainer above, so the corpse is now
            // empty. Remove it from whatever still holds it (map, grave, caravan container,
            // transporter, ...) and destroy it. Thing.Destroy deselects a selected spawned corpse,
            // which also clears the broken inspect pane / character tab.
            if (corpse != null && !corpse.Destroyed)
                DestroyCorpseOfDeletedPawn(corpse);
        }

        private static void DestroyCorpseOfDeletedPawn(Corpse corpse)
        {
            try
            {
                if (corpse == null || corpse.Destroyed) return;

                // A corpse inside a grave/caravan/container is not spawned, and Thing.Destroy does
                // not remove a contained thing from its holdingOwner. Detach it first so the
                // container does not keep an empty, destroyed corpse.
                if (!corpse.Spawned && corpse.holdingOwner != null)
                    corpse.holdingOwner.Remove(corpse);

                if (!corpse.Destroyed)
                    corpse.Destroy(DestroyMode.Vanish);

                // Corpse.Destroy normally notifies the colonist bar while the pawn is still inside.
                // We emptied the corpse before destroying it, so do that notification ourselves.
                if (Current.ProgramState == ProgramState.Playing)
                    Find.ColonistBar.MarkColonistsDirty();
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to destroy the empty corpse of a deleted " +
                              "Pawn; an empty corpse may remain and keep throwing map draw errors: " + ex,
                    0x5448001F);
            }
        }

        private static int PatchPawnDeleteLambdas(Harmony harmony, Type declaringType, MethodInfo discardMethod,
            MethodInfo prefix, MethodInfo postfix)
        {
            int patched = 0;
            foreach (Type nested in declaringType.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
            {
                FieldInfo pawnField = nested.GetField("pawn",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (pawnField == null || pawnField.FieldType != typeof(Pawn)) continue;

                foreach (MethodInfo method in nested.GetMethods(BindingFlags.Instance | BindingFlags.Public |
                                                                BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (method.ReturnType != typeof(void) || method.GetParameters().Length != 0) continue;
                    if (!CallsMethod(method, discardMethod)) continue;

                    harmony.Patch(method, prefix: new HarmonyMethod(prefix), postfix: new HarmonyMethod(postfix));
                    pawnDeleteClosureFields[method.DeclaringType] = pawnField;
                    patched++;
                }
            }
            return patched;
        }

        /// <summary>
        /// True when the method's IL contains a call/callvirt to target (matched by declaring type,
        /// name and parameter types). Used to find compiler-generated lambdas without relying on
        /// their generated names.
        /// </summary>
        private static bool CallsMethod(MethodBase caller, MethodBase target)
        {
            if (caller == null || target == null) return false;
            MethodBody body = caller.GetMethodBody();
            if (body == null) return false;
            byte[] il = body.GetILAsByteArray();
            if (il == null) return false;

            Type[] typeArgs = caller.DeclaringType != null && caller.DeclaringType.IsGenericType
                ? caller.DeclaringType.GetGenericArguments()
                : null;
            Type[] methodArgs = caller.IsGenericMethod ? caller.GetGenericArguments() : null;

            for (int i = 0; i + 4 < il.Length; i++)
            {
                byte op = il[i];
                if (op != 0x28 && op != 0x6F) continue; // call / callvirt

                int token = BitConverter.ToInt32(il, i + 1);
                MethodBase resolved;
                try
                {
                    resolved = caller.Module.ResolveMethod(token, typeArgs, methodArgs);
                }
                catch
                {
                    continue;
                }

                if (resolved == null || resolved.Name != target.Name ||
                    resolved.DeclaringType != target.DeclaringType) continue;

                ParameterInfo[] expected = target.GetParameters();
                ParameterInfo[] actual = resolved.GetParameters();
                if (actual.Length != expected.Length) continue;
                bool same = true;
                for (int p = 0; p < actual.Length; p++)
                {
                    if (actual[p].ParameterType != expected[p].ParameterType)
                    {
                        same = false;
                        break;
                    }
                }
                if (same) return true;
            }

            return false;
        }
    }
}
