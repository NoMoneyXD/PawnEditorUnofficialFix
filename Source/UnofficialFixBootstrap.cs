using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using PawnEditor;
using Verse;

namespace PawnEditorUnofficialFix
{
    /// <summary>
    /// Pawn Editor 1.7 patches Scribe_References.Look&lt;ILoadReferenceable&gt;().
    /// Pawn.Editor's game calls are closed instantiations such as Look&lt;Faction&gt;().
    /// Harmony 3 on RimWorld 1.7 applies a closed patch only to that exact instantiation,
    /// so those calls bypass Pawn Editor's inline reference serializer.
    ///
    /// Patching the open generic definition covers all T : ILoadReferenceable, including
    /// types added by other mods. The prefix delegates to Pawn Editor's existing logic;
    /// it does not replace or change Pawn Editor's files or its own Harmony instance.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class UnofficialFixBootstrap
    {
        public const string HarmonyId = "nomoneyxd.pawneditorunofficialfix";

        static UnofficialFixBootstrap()
        {
            try
            {
                UnofficialFixPatches.Install();
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Failed to install the core patches. " +
                          "No save or load should be attempted until this is fixed.\n" + ex);
            }
        }
    }

    public static partial class UnofficialFixPatches
    {
        private static bool installed;
        private static FieldInfo currentlyWorkingField;
        private static FieldInfo currentPawnField;
        private static FieldInfo currentItemField;

        public static void Install()
        {
            if (installed) return;

            // Do not select the WeakReference<T> overload.
            MethodInfo look = typeof(Scribe_References)
                .GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(method =>
                {
                    if (method.Name != nameof(Scribe_References.Look) || !method.IsGenericMethodDefinition)
                        return false;
                    ParameterInfo[] parameters = method.GetParameters();
                    if (parameters.Length != 3 || !parameters[0].ParameterType.IsByRef)
                        return false;
                    Type elementType = parameters[0].ParameterType.GetElementType();
                    return elementType != null && elementType.IsGenericParameter;
                });

            MethodInfo prefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(LookPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            if (prefix == null)
                throw new MissingMethodException(typeof(UnofficialFixPatches).FullName, nameof(LookPrefix));

            currentlyWorkingField = AccessTools.Field(typeof(SaveLoadUtility), "currentlyWorking");
            currentPawnField = AccessTools.Field(typeof(SaveLoadUtility), "currentPawn");
            currentItemField = AccessTools.Field(typeof(SaveLoadUtility), "currentItem");
            if (currentlyWorkingField == null || currentPawnField == null || currentItemField == null)
                throw new MissingFieldException(typeof(SaveLoadUtility).FullName,
                    "currentlyWorking/currentPawn/currentItem");

            MethodInfo loadReferenceData = AccessTools.Method(typeof(SaveLoadUtility),
                nameof(SaveLoadUtility.LoadReferenceData));
            MethodInfo loadReferenceDataPrefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(LoadReferenceDataPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            if (loadReferenceData == null || loadReferenceDataPrefix == null)
                throw new MissingMethodException(typeof(SaveLoadUtility).FullName,
                    nameof(SaveLoadUtility.LoadReferenceData));

            var harmony = new Harmony(UnofficialFixBootstrap.HarmonyId);
            harmony.Patch(look, prefix: new HarmonyMethod(prefix));
            harmony.Patch(loadReferenceData, prefix: new HarmonyMethod(loadReferenceDataPrefix));
            InstallThoughtPatches(harmony);
            InstallTableCachePatches(harmony);

            bool tableAutoRefreshFixInstalled = false;
            try
            {
                InstallUITableAutoRefreshPatch(harmony);
                tableAutoRefreshFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the automatic UITable row refresh. " +
                          "The other fixes are still active, but tables can still show stale values after " +
                          "in-place edits such as Gear > Quick actions > Repair all.\n" + ex);
            }

            bool pawnListIntegrityFixInstalled = false;
            try
            {
                InstallPawnListIntegrityPatch(harmony);
                pawnListIntegrityFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the Pawn list duplicate guard. " +
                          "The other fixes are still active, but a colony with a caravan can still show " +
                          "Colony/World Pawn rows under the wrong headings or act on the wrong location.\n" + ex);
            }

            bool favoriteColorFixInstalled = false;
            try
            {
                InstallFavoriteColorPatch(harmony);
                favoriteColorFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the FavoriteColor save fix. " +
                          "The other fixes are still active, but favorite-color edits will still be lost on reload.\n" + ex);
            }

            bool animalMechAgeFixInstalled = false;
            try
            {
                InstallAnimalMechAgeBufferPatch(harmony);
                animalMechAgeFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the Animal/Mech Age buffer reset. " +
                          "The other fixes are still active, but the Age field will keep showing the previous " +
                          "Pawn's value after switching Pawns until it is edited.\n" + ex);
            }

            bool animalMechAgeLimitFixInstalled = false;
            try
            {
                InstallAnimalMechAgeLimitPatch(harmony);
                animalMechAgeLimitFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the Animal/Mech negative age limit. " +
                          "The other fixes are still active, but negative ages can still be set and cause " +
                          "'Tried to calculate period for negative ticks' errors.\n" + ex);
            }

            bool noFactionCategoryFixInstalled = false;
            try
            {
                InstallNoFactionCategoryFix(harmony);
                noFactionCategoryFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the No Faction category restriction. " +
                          "The other fixes are still active, but choosing No Faction and then Animals or Mechs " +
                          "can still show a Human pawn with the Animal/Mech tabs.\n" + ex);
            }

            bool noFactionHumanListFixInstalled = false;
            try
            {
                InstallNoFactionHumanListFix(harmony);
                noFactionHumanListFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the No Faction human list filter. " +
                          "The other fixes are still active, but choosing No Faction in a colony with a " +
                          "factionless mechanoid still throws NullReferenceException every frame and the " +
                          "editor window cannot draw.\n" + ex);
            }

            bool healthIconFixInstalled = false;
            try
            {
                InstallHealthIconPatch(harmony);
                healthIconFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the Health tab icon guard. " +
                          "The other fixes are still active, but Hediffs without a state icon still log " +
                          "'null texture passed to GUI.DrawTexture' every frame.\n" + ex);
            }

            bool elementStackReentrancyFixInstalled = false;
            try
            {
                InstallElementStackReentrancyPatch(harmony);
                elementStackReentrancyFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the reentrant element-stack guard. " +
                          "The other fixes are still active, but removing a Trait can still throw " +
                          "ArgumentOutOfRangeException from GenUI.DrawElementStack and leave the editor's " +
                          "scroll view unbalanced.\n" + ex);
            }

            bool traitDeletionDeferralFixInstalled = false;
            try
            {
                InstallTraitDeletionDeferralPatch(harmony);
                traitDeletionDeferralFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the deferred Trait-removal guard. " +
                          "The other fixes are still active, but removing a Trait from the left panel can " +
                          "still interrupt the editor window while its element stack is being drawn.\n" + ex);
            }

            bool preceptRoleFixInstalled = false;
            try
            {
                InstallPreceptRoleNullOldFactionFix(harmony);
                preceptRoleFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the Ideology role faction-change fix. " +
                          "The other fixes are still active, but changing the faction of a factionless pawn " +
                          "that holds an Ideology role can still throw NullReferenceException.\n" + ex);
            }

            bool roleAssignmentGuardFixInstalled = false;
            try
            {
                InstallRoleAssignmentGuardPatch(harmony);
                roleAssignmentGuardFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the Ideology role assignment guard. " +
                          "The other fixes are still active, but assigning a role to a pawn that vanilla " +
                          "rejects (no faction, dead/destroyed, etc.) can still log " +
                          "'Invalid pawn assigned to ... role'.\n" + ex);
            }

            bool equipmentLootDeleteFixInstalled = false;
            try
            {
                InstallEquipmentLootDeletePatch(harmony);
                equipmentLootDeleteFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the Equipment/Loot row delete fix. " +
                          "The other fixes are still active, but deleting an item from the in-game Items tab " +
                          "can leave the destroyed row in the list and keep logging item-lookup errors.\n" + ex);
            }

            bool discardGuardFixInstalled = false;
            try
            {
                InstallDiscardGuardPatches(harmony);
                discardGuardFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the already-discarded guard. " +
                          "The other fixes are still active, but Pawn Editor's Destroy+Discard delete buttons " +
                          "can keep logging 'Tried to discard ... whose state is -3'.\n" + ex);
            }

            bool pawnDeletionFixInstalled = false;
            try
            {
                InstallPawnDeletionPreparationPatches(harmony);
                pawnDeletionFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the pawn deletion fixes. " +
                          "The other fixes are still active, but deleting a Pawn can log 'Tried to discard ... " +
                          "whose state is 0/-1', leave the row in the editor, or leave the Faction Animal/Mech " +
                          "page stale.\n" + ex);
            }

            bool relationsCleanupFixInstalled = false;
            try
            {
                InstallRelationsCleanupPatch(harmony);
                relationsCleanupFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the null-tolerant relations cleanup. " +
                          "The other fixes are still active, but deleting a Pawn with one-sided or missing " +
                          "relations (common after a Colony load) can still throw NullReferenceException " +
                          "from ClearAllRelations.\n" + ex);
            }

            bool copyPasteFixInstalled = false;
            try
            {
                InstallCopyPastePatch(harmony);
                copyPasteFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the Copy/Paste fix. " +
                          "The other fixes are still active, but pasted possessions are still skipped and " +
                          "the Animal/Mech animals table is still not refreshed after Paste.\n" + ex);
            }

            bool devButtonToggleFixInstalled = false;
            try
            {
                InstallDevButtonTogglePatch(harmony);
                devButtonToggleFixInstalled = true;
            }
            catch (Exception ex)
            {
                Log.Error("[Pawn Editor Unofficial Fix] Could not install the DevButton toggle fix. " +
                          "The other fixes are still active, but clicking the Pawn Editor button in the " +
                          "debug toolbar while the editor is open will still close and immediately reopen " +
                          "the editor.\n" + ex);
            }

            installed = true;

            Log.Message("[Pawn Editor Unofficial Fix] Installed open-generic prefix on " +
                        "Scribe_References.Look<T>(ref T, string, bool); " +
                        "Pawn Editor reference interning now applies to every T : ILoadReferenceable. " +
                        "Also patched Pawn Editor's __FACTIONIDEO/__CURRENTPAWN fallback during load. " +
                        "Also installed the Thought row deletion fix. " +
                        "Also installed the table-cache refresh fixes (Gear, Equipment/Loot, Animal/Mech and " +
                        "Settlements tabs on editor open, and a full editor refresh after loading a file). " +
                        (tableAutoRefreshFixInstalled
                            ? "Also installed the automatic UITable row refresh (every table rebuilds its rows " +
                              "at each Repaint)."
                            : " WARNING: the automatic UITable row refresh was NOT installed (see error above).") +
                        (pawnListIntegrityFixInstalled
                            ? " Also installed the Pawn list duplicate guard. "
                            : " WARNING: the Pawn list duplicate guard was NOT installed (see error above). ") +
                        (favoriteColorFixInstalled
                            ? "Also installed the FavoriteColor save fix."
                            : "WARNING: the FavoriteColor save fix was NOT installed (see error above).") +
                        (animalMechAgeFixInstalled
                            ? " Also installed the Animal/Mech Age display fix."
                            : " WARNING: the Animal/Mech Age display fix was NOT installed (see error above).") +
                        (animalMechAgeLimitFixInstalled
                            ? " Also installed the Animal/Mech negative age limit."
                            : " WARNING: the Animal/Mech negative age limit was NOT installed (see error above).") +
                        (noFactionCategoryFixInstalled
                            ? " Also installed the No Faction category restriction."
                            : " WARNING: the No Faction category restriction was NOT installed (see error above).") +
                        (noFactionHumanListFixInstalled
                            ? " Also installed the No Faction human list filter and unnamed-Pawn table guard."
                            : " WARNING: the No Faction human list filter was NOT installed (see error above).") +
                        (healthIconFixInstalled
                            ? " Also installed the Health tab icon guard."
                            : " WARNING: the Health tab icon guard was NOT installed (see error above).") +
                        (elementStackReentrancyFixInstalled
                            ? " Also installed the reentrant element-stack guard for GenUI.DrawElementStack."
                            : " WARNING: the reentrant element-stack guard was NOT installed (see error above).") +
                        (traitDeletionDeferralFixInstalled
                            ? " Also installed the deferred Trait-removal guard for the Pawn Editor left panel."
                            : " WARNING: the deferred Trait-removal guard was NOT installed (see error above).") +
                        (preceptRoleFixInstalled
                            ? " Also installed the Ideology role faction-change null guard."
                            : " WARNING: the Ideology role faction-change null guard was NOT installed (see error above).") +
                        (roleAssignmentGuardFixInstalled
                            ? " Also installed the Ideology role assignment guard."
                            : " WARNING: the Ideology role assignment guard was NOT installed (see error above).") +
                        (equipmentLootDeleteFixInstalled
                            ? " Also installed the Equipment/Loot row delete fix."
                            : " WARNING: the Equipment/Loot row delete fix was NOT installed (see error above).") +
                        (discardGuardFixInstalled
                            ? " Also installed the already-discarded no-op guard."
                            : " WARNING: the already-discarded no-op guard was NOT installed (see error above).") +
                        (pawnDeletionFixInstalled
                            ? " Also installed the pawn deletion preparation and refresh fixes."
                            : " WARNING: the pawn deletion preparation and refresh fixes were NOT installed (see error above).") +
                        (relationsCleanupFixInstalled
                            ? " Also installed the null-tolerant relations cleanup."
                            : " WARNING: the null-tolerant relations cleanup was NOT installed (see error above).") +
                        (copyPasteFixInstalled
                            ? " Also installed the Copy/Paste fix."
                            : " WARNING: the Copy/Paste fix was NOT installed (see error above).") +
                        (devButtonToggleFixInstalled
                            ? " Also installed the DevButton toggle fix."
                            : " WARNING: the DevButton toggle fix was NOT installed (see error above).") +
                        " Pawn Editor assembly: " + typeof(SaveLoadUtility).Assembly.GetName().Version +
                        ", Harmony: " + typeof(Harmony).Assembly.GetName().Version);
        }

        /// <summary>
        /// Matches Scribe_References.Look&lt;T&gt;(ref T refee, string label, bool saveDestroyedThings = false).
        /// Pawn Editor already patches the exact ILoadReferenceable instantiation itself; let that
        /// prefix handle that one so the two owners can never both write the same XML node.
        /// Every other closed instantiation reaches Pawn Editor's existing InterceptReferences.
        /// </summary>
        private static bool LookPrefix<T>(ref T refee, string label) where T : ILoadReferenceable
        {
            if (typeof(T) == typeof(ILoadReferenceable)) return true;

            ILoadReferenceable referenceable = refee;
            bool runOriginal = SaveLoadUtility.InterceptReferences(ref referenceable, label);

            if (!ReferenceEquals(referenceable, refee))
                refee = referenceable == null ? default(T) : (T)referenceable;

            return runOriginal;
        }

        /// <summary>
        /// During FinalizeLoading, ScribeLoader resolves nested IExposables before the top-level Pawn.
        /// Pawn Editor's currentPawn is set only by a prefix on Pawn.ExposeData, so it is null while
        /// Pawn_IdeoTracker resolves "__FACTIONIDEO". That used to return null; vanilla then assigns
        /// a fallback ideo through SetIdeo(), which also randomizes certainty. The top-level item is
        /// already known to Pawn Editor, so use it as the fallback for the two pawn-relative tokens.
        /// </summary>
        private static bool LoadReferenceDataPrefix(string data, ref ILoadReferenceable __result)
        {
            if (data != "__FACTIONIDEO" && data != "__CURRENTPAWN") return true;
            if (!(currentlyWorkingField.GetValue(null) is bool working) || !working) return true;

            Pawn pawn = currentPawnField.GetValue(null) as Pawn;
            if (pawn == null) pawn = currentItemField.GetValue(null) as Pawn;

            if (data == "__CURRENTPAWN")
            {
                __result = pawn;
                return false;
            }

            __result = pawn?.Faction?.ideos?.PrimaryIdeo;
            return false;
        }
    }
}
