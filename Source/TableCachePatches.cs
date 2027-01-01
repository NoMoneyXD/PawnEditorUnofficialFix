using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using PawnEditor;
using RimWorld;
using UnityEngine;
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
    ///
    /// The individual clears only cover the moments Pawn Editor knows about. In-place edits (for
    /// example Gear > Quick actions > Repair all changing HitPoints, or any other mod changing the
    /// selected Pawn/Thing while the editor is open) keep the same target and hash, so they left
    /// the cached rows stale. InstallUITableAutoRefreshPatch makes every UITable&lt;T&gt; used by
    /// the editor rebuild its rows from the current state on every GUI pass that draws it. That fixes
    /// the table at its source instead of relying on every call site to remember ClearCache().
    /// </summary>
    public static partial class UnofficialFixPatches
    {
        private static FieldInfo pawnTabWorkersField;
        private static FieldInfo factionTabWorkersField;
        private static readonly Dictionary<Type, FieldInfo> uiTableTargetFields = new Dictionary<Type, FieldInfo>();
        private static bool uiTableAutoRefreshObserved;
        private static bool uiTableRefreshErrorLogged;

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

        /// <summary>
        /// Harmony 3 cannot patch the open generic type's OnGUI directly on RimWorld 1.7 (it
        /// throws NotSupportedException while creating the wrapper). Instead, discover every closed
        /// UITable&lt;T&gt; the editor actually uses (from fields and method signatures in the
        /// PawnEditor assembly and any loaded assembly that references it) and patch OnGUI on each
        /// closed type. That covers every table without patching individual call sites, including
        /// table target types Pawn Editor may add later.
        /// </summary>
        private static void InstallUITableAutoRefreshPatch(Harmony harmony)
        {
            MethodInfo prefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(UITableOnGuiPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            if (prefix == null)
                throw new MissingMethodException(typeof(UnofficialFixPatches).FullName, nameof(UITableOnGuiPrefix));

            var targetTypes = new HashSet<Type>();
            Assembly pawnEditorAssembly = typeof(EditorUI).Assembly;
            CollectUITableTargetTypes(pawnEditorAssembly, targetTypes);

            string pawnEditorAssemblyName = pawnEditorAssembly.GetName().Name;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly == pawnEditorAssembly || assembly.IsDynamic) continue;
                try
                {
                    if (assembly.GetReferencedAssemblies()
                        .Any(reference => reference.Name == pawnEditorAssemblyName))
                        CollectUITableTargetTypes(assembly, targetTypes);
                }
                catch
                {
                    // A broken or unloadable mod assembly must not prevent the editor's own tables
                    // from being fixed.
                }
            }

            if (targetTypes.Count == 0)
                throw new MissingMethodException("Pawn Editor's UITable<T> usages", "no closed UITable<T> target type found");

            var patchedTypes = new List<string>();
            foreach (Type targetType in targetTypes.OrderBy(type => type.FullName, StringComparer.Ordinal))
            {
                try
                {
                    Type closedTable = typeof(UITable<>).MakeGenericType(targetType);
                    MethodInfo onGui = closedTable.GetMethod("OnGUI",
                        BindingFlags.Instance | BindingFlags.Public, null,
                        new[] { typeof(Rect), targetType }, null);
                    if (onGui == null) continue;

                    // The FieldInfo must come from the closed table type. A FieldInfo obtained from
                    // the open generic type UITable<> throws InvalidOperationException from
                    // GetValue/SetValue ("Late bound operations cannot be performed on fields with
                    // types for which Type.ContainsGenericParameters is true").
                    FieldInfo targetField = closedTable.GetField("target",
                        BindingFlags.Instance | BindingFlags.NonPublic);
                    if (targetField == null)
                    {
                        Log.Warning("[Pawn Editor Unofficial Fix] Could not install the automatic UITable refresh on " +
                                    "UITable<" + targetType.FullName + ">: field 'target' was not found");
                        continue;
                    }

                    harmony.Patch(onGui, prefix: new HarmonyMethod(prefix));
                    uiTableTargetFields[closedTable] = targetField;
                    patchedTypes.Add(targetType.FullName ?? targetType.Name);
                }
                catch (Exception ex)
                {
                    Log.Warning("[Pawn Editor Unofficial Fix] Could not install the automatic UITable refresh on " +
                                "UITable<" + targetType.FullName + ">: " + ex);
                }
            }

            if (patchedTypes.Count == 0)
                throw new MissingMethodException("Pawn Editor's UITable<T>.OnGUI", "no table target type could be patched");

            Log.Message("[Pawn Editor Unofficial Fix] Installed automatic UITable row refresh on " +
                        patchedTypes.Count + " table target type(s): " + string.Join(", ", patchedTypes));
        }

        /// <summary>
        /// Before each table draw, drop only its cached target (not cachedRect, so column widths are
        /// not recomputed). The original CheckRecache then sees target == null, runs GetRows and
        /// sorts the fresh rows, and stores the real target again. Every table is therefore rebuilt
        /// from the live game state on every GUI pass that draws it, so any in-place edit is visible
        /// without the editing code calling ClearCache(). The event type is deliberately not checked:
        /// an earlier version only invalidated on Repaint, which did not refresh the Gear table on
        /// RimWorld 1.7's runtime.
        /// </summary>
        private static void UITableOnGuiPrefix(object __instance)
        {
            try
            {
                if (__instance == null) return;

                Type closedTableType = __instance.GetType();
                if (!uiTableTargetFields.TryGetValue(closedTableType, out FieldInfo targetField)) return;

                if (!uiTableAutoRefreshObserved)
                {
                    uiTableAutoRefreshObserved = true;
                    Event current = Event.current;
                    Log.Message("[Pawn Editor Unofficial Fix] Automatic UITable row refresh is running " +
                                "(first call: " + closedTableType.Name + ", GUI pass: " +
                                (current != null ? current.type.ToString() : "<none>") + ")");
                }

                if (targetField.GetValue(__instance) == null) return;

                Type[] arguments = closedTableType.IsGenericType ? closedTableType.GetGenericArguments() : null;
                bool valueTypeTarget = arguments != null && arguments.Length == 1 && arguments[0].IsValueType;
                targetField.SetValue(__instance,
                    valueTypeTarget ? Activator.CreateInstance(arguments[0]) : null);
            }
            catch (Exception ex)
            {
                if (!uiTableRefreshErrorLogged)
                {
                    uiTableRefreshErrorLogged = true;
                    Log.Error("[Pawn Editor Unofficial Fix] Failed to refresh a UITable row cache: " + ex);
                }
            }
        }

        private static void CollectUITableTargetTypes(Assembly assembly, HashSet<Type> targetTypes)
        {
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.Where(type => type != null).ToArray();
            }
            catch
            {
                return;
            }

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static |
                                       BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            foreach (Type type in types)
            {
                if (type == null) continue;
                try
                {
                    foreach (FieldInfo field in type.GetFields(flags))
                        CollectUITableTargetType(field.FieldType, targetTypes);
                    foreach (MethodInfo method in type.GetMethods(flags))
                    {
                        CollectUITableTargetType(method.ReturnType, targetTypes);
                        foreach (ParameterInfo parameter in method.GetParameters())
                            CollectUITableTargetType(parameter.ParameterType, targetTypes);
                    }

                    foreach (PropertyInfo property in type.GetProperties(flags))
                        CollectUITableTargetType(property.PropertyType, targetTypes);
                }
                catch
                {
                    // Some compiler-generated or malformed types cannot be reflected; ignore them.
                }
            }
        }

        /// <summary>
        /// Adds T for every occurrence of UITable&lt;T&gt; in a type, including occurrences nested
        /// inside another generic type such as Dictionary&lt;string, UITable&lt;Faction&gt;&gt;.
        /// </summary>
        private static void CollectUITableTargetType(Type type, HashSet<Type> targetTypes)
        {
            if (type == null || type.IsGenericParameter || type.ContainsGenericParameters) return;
            if (type.HasElementType)
            {
                CollectUITableTargetType(type.GetElementType(), targetTypes);
                return;
            }

            if (!type.IsGenericType) return;
            if (type.GetGenericTypeDefinition() == typeof(UITable<>))
            {
                Type[] arguments = type.GetGenericArguments();
                if (arguments.Length == 1 && !arguments[0].ContainsGenericParameters) targetTypes.Add(arguments[0]);
                return;
            }

            foreach (Type argument in type.GetGenericArguments())
                CollectUITableTargetType(argument, targetTypes);
        }
    }
}
