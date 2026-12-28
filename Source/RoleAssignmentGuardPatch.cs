using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace PawnEditorUnofficialFix
{
    public static partial class UnofficialFixPatches
    {
        private const string RoleRequiresFactionKey = "PawnEditorUnofficialFix.RoleRequiresFaction";
        private const string RoleRequiresFreeColonistKey = "PawnEditorUnofficialFix.RoleRequiresFreeColonist";
        private const string RoleRequiresLivingKey = "PawnEditorUnofficialFix.RoleRequiresLiving";
        private const string RoleRequirementsNotMetKey = "PawnEditorUnofficialFix.RoleRequirementsNotMet";
        private const string RoleNotAllowedKey = "PawnEditorUnofficialFix.RoleNotAllowed";

        private static MethodInfo roleValidatePawnMethod;

        /// <summary>
        /// Pawn Editor builds its Role dropdown from Ideo.cachedPossibleRoles without checking
        /// Precept_Role.ValidatePawn, so it offers roles to pawns that vanilla rejects: pawns with
        /// no faction, dead/destroyed pawns, player-faction pawns that are not free non-slave
        /// colonists, and pawns that do not meet the role's requirements. Choosing such a role
        /// calls Precept_RoleSingle.Assign, which logs "Invalid pawn assigned to <role> role" and
        /// still writes the role; the same validation then removes it during RecacheActivity or
        /// ExposeData.
        ///
        /// Keep Pawn Editor's menu, but wrap each role option's assign action. Reuse vanilla's
        /// Precept_Role.ValidatePawn; when it rejects the pawn, show a localized reason and skip
        /// the assignment. Pawns that pass vanilla validation are unaffected, and "None" can
        /// always clear an existing role.
        /// </summary>
        private static void InstallRoleAssignmentGuardPatch(Harmony harmony)
        {
            Type bioTab = AccessTools.TypeByName("PawnEditor.TabWorker_Bio_Humanlike");
            if (bioTab == null)
                throw new TypeLoadException(
                    "PawnEditor.TabWorker_Bio_Humanlike was not found in the loaded Pawn Editor assembly.");

            roleValidatePawnMethod = AccessTools.Method(typeof(Precept_Role), "ValidatePawn",
                new[] { typeof(Pawn) });
            if (roleValidatePawnMethod == null)
                throw new MissingMethodException(typeof(Precept_Role).FullName, "ValidatePawn(Pawn)");

            MethodInfo roleOptionFactory = FindRoleOptionFactory(bioTab);
            MethodInfo postfix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(RoleOptionAssignmentGuardPostfix), BindingFlags.NonPublic | BindingFlags.Static);
            if (postfix == null)
                throw new MissingMethodException(typeof(UnofficialFixPatches).FullName,
                    nameof(RoleOptionAssignmentGuardPostfix));

            harmony.Patch(roleOptionFactory, postfix: new HarmonyMethod(postfix));
            Log.Message("[Pawn Editor Unofficial Fix] Installed the Ideology role assignment guard on " +
                        roleOptionFactory.DeclaringType?.FullName + "." + roleOptionFactory.Name);
        }

        /// <summary>
        /// The role dropdown is built by a compiler-generated lambda in DoGroups:
        /// FloatMenuOption &lt;DoGroups&gt;b__N(Precept_Role). Locate it by signature instead of
        /// hard-coding its generated name, matching how the No Faction category patch finds the
        /// left-panel option factory.
        /// </summary>
        private static MethodInfo FindRoleOptionFactory(Type bioTab)
        {
            MethodInfo found = null;
            foreach (Type nested in bioTab.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
            {
                foreach (MethodInfo method in nested.GetMethods(BindingFlags.Instance | BindingFlags.Static |
                                                                BindingFlags.Public | BindingFlags.NonPublic |
                                                                BindingFlags.DeclaredOnly))
                {
                    if (method.ReturnType != typeof(FloatMenuOption)) continue;
                    ParameterInfo[] parameters = method.GetParameters();
                    if (parameters.Length != 1 || parameters[0].ParameterType != typeof(Precept_Role)) continue;
                    if (method.Name.IndexOf("DoGroups", StringComparison.Ordinal) < 0) continue;

                    if (found != null)
                        throw new AmbiguousMatchException(
                            "More than one Pawn Editor role menu option factory was found: " +
                            found.DeclaringType?.FullName + "." + found.Name + " and " +
                            method.DeclaringType?.FullName + "." + method.Name);

                    found = method;
                }
            }

            if (found == null)
                throw new MissingMethodException(
                    "Pawn Editor's role menu option factory " +
                    "(FloatMenuOption(Precept_Role) declared inside DoGroups) was not found.");

            return found;
        }

        /// <summary>
        /// __instance is the compiler-generated closure that owns the role option. It references
        /// the outer DoGroups closure, whose pawn field identifies the Pawn being edited.
        /// __0 is the Precept_Role this option would assign.
        /// </summary>
        private static void RoleOptionAssignmentGuardPostfix(object __instance, Precept_Role __0,
            FloatMenuOption __result)
        {
            try
            {
                if (__result == null || __0 == null || __result.action == null) return;

                Pawn pawn = FindPawnInRoleMenuClosure(__instance);
                if (pawn == null) return;
                if (pawn.Ideo != null && ReferenceEquals(pawn.Ideo.GetRole(pawn), __0))
                    return; // Pawn Editor's action already treats the current role as a no-op.

                string rejectionKey = RoleAssignmentRejectionKey(__0, pawn);
                if (rejectionKey == null) return;

                Action original = __result.action;
                __result.action = delegate
                {
                    try
                    {
                        string currentRejectionKey = RoleAssignmentRejectionKey(__0, pawn);
                        if (currentRejectionKey != null)
                        {
                            Messages.Message(currentRejectionKey.Translate(),
                                MessageTypeDefOf.RejectInput, false);
                            return;
                        }

                        original();
                    }
                    catch (Exception ex)
                    {
                        Log.ErrorOnce(
                            "[Pawn Editor Unofficial Fix] Failed to assign an Ideology role: " + ex,
                            0x5448000F);
                    }
                };
                __result.tooltip = new TipSignal(rejectionKey.Translate());
            }
            catch (Exception ex)
            {
                Log.ErrorOnce(
                    "[Pawn Editor Unofficial Fix] Failed to guard an Ideology role option: " + ex,
                    0x5448000E);
            }
        }

        /// <summary>
        /// Use vanilla Precept_Role.ValidatePawn as the authority. When it returns false, return
        /// the keyed message for the first condition that explains why, in the same order as the
        /// vanilla checks (except that dead/destroyed is reported first because it is the clearest
        /// reason for a corpse).
        /// </summary>
        private static string RoleAssignmentRejectionKey(Precept_Role role, Pawn pawn)
        {
            if (role == null || pawn == null || roleValidatePawnMethod == null) return null;
            if ((bool)roleValidatePawnMethod.Invoke(role, new object[] { pawn })) return null;

            if (pawn.Destroyed || pawn.Dead) return RoleRequiresLivingKey;
            if (pawn.Faction == null) return RoleRequiresFactionKey;
            if (pawn.Faction.IsPlayer && !pawn.IsFreeNonSlaveColonist) return RoleRequiresFreeColonistKey;
            if (!role.RequirementsMet(pawn)) return RoleRequirementsNotMetKey;
            return RoleNotAllowedKey;
        }

        private static Pawn FindPawnInRoleMenuClosure(object closure)
        {
            if (closure == null) return null;

            // The generated closures are nested directly in TabWorker_Bio_Humanlike.
            Type bioTab = closure.GetType().DeclaringType;
            if (bioTab == null) return null;

            return FindPawnInClosure(closure, bioTab, new HashSet<object>(), 0);
        }

        /// <summary>
        /// Walk only compiler-generated closure fields nested in the tab worker. This avoids
        /// descending into unrelated object graphs such as Ideo, lists, or the Pawn itself.
        /// </summary>
        private static Pawn FindPawnInClosure(object closure, Type bioTab, HashSet<object> visited, int depth)
        {
            if (closure == null || depth > 8) return null;
            if (!visited.Add(closure)) return null;

            foreach (FieldInfo field in closure.GetType().GetFields(BindingFlags.Instance |
                                                                    BindingFlags.Public |
                                                                    BindingFlags.NonPublic))
            {
                object value = field.GetValue(closure);
                if (value is Pawn pawn) return pawn;
                if (value == null) continue;

                Type valueType = value.GetType();
                if (!valueType.IsNested || valueType.DeclaringType != bioTab) continue;

                Pawn nested = FindPawnInClosure(value, bioTab, visited, depth + 1);
                if (nested != null) return nested;
            }

            return null;
        }
    }
}
