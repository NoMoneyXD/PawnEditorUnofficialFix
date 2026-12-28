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
        private static FieldInfo showFactionInfoField;

        /// <summary>
        /// Pawn Editor's No Faction branch only reads factionless pawns through
        /// PawnEditor_PawnsFinder.GetHumanPawnsWithoutFaction() and never filters that list by
        /// the selected category. CheckChangeTabGroup still chooses the tab group from
        /// selectedCategory, however, so keeping Animals or Mechs selected while No Faction is
        /// active draws a no-faction Human with the Animal/Mech Bio tab worker (and the Save
        /// and Load menus use the Animal/Mech file folder too).
        ///
        /// Treat Humans as the only valid category while selectedFaction is null:
        ///  * force it before any recache or tab-group decision, so stale state and the
        ///    category menu's own delegates can never leave Animals/Mechs active;
        ///  * disable the Animals and Mechs entries in the left panel's category dropdown
        ///    while No Faction is active, so the invalid state is not offered;
        ///  * leave a faction overview when No Faction is chosen, because there is no faction
        ///    to show and the editor should return to the Human pawn page.
        /// </summary>
        private static void InstallNoFactionCategoryFix(Harmony harmony)
        {
            MethodInfo guardPrefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(NoFactionCategoryGuardPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            MethodInfo optionPostfix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(NoFactionCategoryOptionPostfix), BindingFlags.NonPublic | BindingFlags.Static);
            if (guardPrefix == null || optionPostfix == null)
                throw new MissingMethodException(typeof(UnofficialFixPatches).FullName,
                    "NoFactionCategoryGuardPrefix/NoFactionCategoryOptionPostfix");

            MethodInfo doRecache = AccessTools.Method(typeof(EditorUI), nameof(EditorUI.DoRecache));
            MethodInfo recacheNoFaction = AccessTools.Method(typeof(EditorUI), nameof(EditorUI.RecachePawnListWithNoFactionPawns));
            MethodInfo checkTabGroup = AccessTools.Method(typeof(EditorUI), nameof(EditorUI.CheckChangeTabGroup));
            if (doRecache == null || recacheNoFaction == null || checkTabGroup == null)
                throw new MissingMethodException(typeof(EditorUI).FullName,
                    "DoRecache/RecachePawnListWithNoFactionPawns/CheckChangeTabGroup");

            showFactionInfoField = AccessTools.Field(typeof(EditorUI), "showFactionInfo");
            if (showFactionInfoField == null || showFactionInfoField.FieldType != typeof(bool))
                throw new MissingFieldException(typeof(EditorUI).FullName, "showFactionInfo");

            MethodInfo categoryOptionFactory = FindNoFactionCategoryOptionFactory();

            harmony.Patch(doRecache, prefix: new HarmonyMethod(guardPrefix));
            harmony.Patch(recacheNoFaction, prefix: new HarmonyMethod(guardPrefix));
            harmony.Patch(checkTabGroup, prefix: new HarmonyMethod(guardPrefix));
            harmony.Patch(categoryOptionFactory, postfix: new HarmonyMethod(optionPostfix));

            Log.Message("[Pawn Editor Unofficial Fix] Installed the No Faction category restriction on " +
                        typeof(EditorUI).FullName + ".DoRecache, RecachePawnListWithNoFactionPawns and " +
                        "CheckChangeTabGroup, and on the category menu option factory " +
                        categoryOptionFactory.DeclaringType?.FullName + "." + categoryOptionFactory.Name);
        }

        /// <summary>
        /// The left panel builds one FloatMenuOption per PawnCategory in a compiler-generated
        /// lambda. Locate that lambda by its signature instead of hard-coding the compiler's
        /// containing type or method name.
        /// </summary>
        private static MethodInfo FindNoFactionCategoryOptionFactory()
        {
            Type editorType = typeof(EditorUI);
            MethodInfo found = null;
            foreach (Type nested in editorType.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
            {
                foreach (MethodInfo method in nested.GetMethods(BindingFlags.Instance | BindingFlags.Static |
                                                                BindingFlags.Public | BindingFlags.NonPublic |
                                                                BindingFlags.DeclaredOnly))
                {
                    if (method.ReturnType != typeof(FloatMenuOption)) continue;
                    ParameterInfo[] parameters = method.GetParameters();
                    if (parameters.Length != 1 || parameters[0].ParameterType != typeof(PawnCategory)) continue;
                    if (method.Name.IndexOf("DoLeftPanel", StringComparison.Ordinal) < 0) continue;

                    if (found != null)
                        throw new AmbiguousMatchException(
                            "More than one Pawn Editor left-panel category option factory was found: " +
                            found.DeclaringType?.FullName + "." + found.Name + " and " +
                            method.DeclaringType?.FullName + "." + method.Name);

                    found = method;
                }
            }

            if (found == null)
                throw new MissingMethodException(
                    "Pawn Editor's left-panel category menu option factory " +
                    "(FloatMenuOption(PawnCategory) declared inside DoLeftPanel) was not found.");

            return found;
        }

        /// <summary>
        /// Runs before every Pawn Editor DoRecache, RecachePawnListWithNoFactionPawns and
        /// CheckChangeTabGroup call. Prefixing all three catches both entry paths (the left
        /// panel calls RecachePawnListWithNoFactionPawns directly while the Bio faction menu
        /// calls DoRecache) and any stale selectedCategory left over from before this patch.
        /// </summary>
        private static void NoFactionCategoryGuardPrefix()
        {
            try
            {
                if (EditorUI.selectedFaction != null) return;

                if (showFactionInfoField != null &&
                    showFactionInfoField.GetValue(null) is bool showFactionInfo && showFactionInfo)
                {
                    showFactionInfoField.SetValue(null, false);
                }

                if (EditorUI.selectedCategory != PawnCategory.Humans)
                    EditorUI.selectedCategory = PawnCategory.Humans;
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to keep the No Faction category on " +
                              "Humans: " + ex, 0x5448000B);
            }
        }

        /// <summary>
        /// Postfix for the left panel's category option factory. Disabling an option makes the
        /// float menu draw it greyed out and ignore clicks, so Animals and Mechs cannot be
        /// selected while No Faction is active.
        /// </summary>
        private static void NoFactionCategoryOptionPostfix(PawnCategory __0, FloatMenuOption __result)
        {
            try
            {
                if (__result == null || EditorUI.selectedFaction != null) return;
                if (__0 == PawnCategory.Humans) return;

                __result.Disabled = true;
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to disable an Animals/Mechs category " +
                              "option while No Faction is selected: " + ex, 0x5448000C);
            }
        }
    }
}
