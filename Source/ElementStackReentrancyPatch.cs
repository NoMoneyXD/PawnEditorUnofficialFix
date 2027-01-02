using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace PawnEditorUnofficialFix
{
    public static partial class UnofficialFixPatches
    {
        private static FieldInfo elementStackRectsField;
        private static FieldInfo elementStackRects2Field;

        [ThreadStatic] private static int elementStackDepth;
        [ThreadStatic] private static Stack<ElementStackSavedLists> elementStackSavedLists;

        private sealed class ElementStackSavedLists
        {
            public readonly object Rects;
            public readonly object Rects2;

            public ElementStackSavedLists(object rects, object rects2)
            {
                Rects = rects;
                Rects2 = rects2;
            }
        }

        /// <summary>
        /// Verse.GenUI.DrawElementStack and DrawElementStackVertical keep their working
        /// lists in two private static fields (tmpRects and tmpRects2), so they are not
        /// reentrant. A drawer delegates to user code; if that code causes another element
        /// stack to be drawn, the nested call clears the lists the outer call is still
        /// iterating. At the end of the outer iteration RemoveAt(0) then throws
        /// ArgumentOutOfRangeException. In Pawn Editor's Trait list the exception escapes
        /// DoLeft before Widgets.EndScrollView, which produces the second log entry about
        /// the mouse position stack.
        ///
        /// Give nested calls their own empty working lists and restore the outer call's
        /// lists when the nested call returns. The outermost call keeps using the original
        /// fields and pays no allocation cost. Both methods are patched because the
        /// vertical variant shares tmpRects with the horizontal one.
        /// </summary>
        private static void InstallElementStackReentrancyPatch(Harmony harmony)
        {
            MethodInfo horizontal = FindElementStackMethod(nameof(GenUI.DrawElementStack));
            MethodInfo vertical = FindElementStackMethod(nameof(GenUI.DrawElementStackVertical));

            elementStackRectsField = AccessTools.Field(typeof(GenUI), "tmpRects");
            elementStackRects2Field = AccessTools.Field(typeof(GenUI), "tmpRects2");
            if (elementStackRectsField == null || elementStackRects2Field == null)
                throw new MissingFieldException(typeof(GenUI).FullName, "tmpRects/tmpRects2");
            ValidateElementStackField(elementStackRectsField);
            ValidateElementStackField(elementStackRects2Field);

            MethodInfo prefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(ElementStackReentrancyPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            if (prefix == null)
                throw new MissingMethodException(typeof(UnofficialFixPatches).FullName,
                    nameof(ElementStackReentrancyPrefix));

            MethodInfo finalizer = typeof(UnofficialFixPatches)
                .GetMethod(nameof(ElementStackReentrancyFinalizer), BindingFlags.NonPublic | BindingFlags.Static);
            if (finalizer == null)
                throw new MissingMethodException(typeof(UnofficialFixPatches).FullName,
                    nameof(ElementStackReentrancyFinalizer));

            harmony.Patch(horizontal, prefix: new HarmonyMethod(prefix), finalizer: new HarmonyMethod(finalizer));
            harmony.Patch(vertical, prefix: new HarmonyMethod(prefix), finalizer: new HarmonyMethod(finalizer));

            Log.Message("[Pawn Editor Unofficial Fix] Installed the reentrant element-stack guard on " +
                        horizontal.DeclaringType?.FullName + "." + horizontal.Name + "<T> and " +
                        vertical.DeclaringType?.FullName + "." + vertical.Name + "<T>");
        }

        private static MethodInfo FindElementStackMethod(string name)
        {
            MethodInfo[] candidates = typeof(GenUI)
                .GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(method => method.Name == name && method.IsGenericMethodDefinition &&
                                 method.GetGenericArguments().Length == 1)
                .ToArray();
            if (candidates.Length != 1)
                throw new MissingMethodException(typeof(GenUI).FullName, name);
            return candidates[0];
        }

        private static void ValidateElementStackField(FieldInfo field)
        {
            Type type = field.FieldType;
            if (!field.IsStatic || !type.IsGenericType || type.GetGenericTypeDefinition() != typeof(List<>))
                throw new InvalidOperationException(typeof(GenUI).FullName + "." + field.Name +
                                                    " is no longer a static List<> and cannot be isolated.");
        }

        private static void ElementStackReentrancyPrefix()
        {
            int depth = elementStackDepth;
            if (depth > 0)
            {
                Stack<ElementStackSavedLists> savedLists = elementStackSavedLists;
                if (savedLists == null)
                {
                    savedLists = new Stack<ElementStackSavedLists>();
                    elementStackSavedLists = savedLists;
                }

                // The original method is about to clear these static lists. Preserve the
                // outer call's lists and give this nested call fresh empty ones.
                savedLists.Push(new ElementStackSavedLists(elementStackRectsField.GetValue(null),
                    elementStackRects2Field.GetValue(null)));
                elementStackRectsField.SetValue(null, Activator.CreateInstance(elementStackRectsField.FieldType));
                elementStackRects2Field.SetValue(null, Activator.CreateInstance(elementStackRects2Field.FieldType));
            }

            elementStackDepth = depth + 1;
        }

        private static Exception ElementStackReentrancyFinalizer(Exception __exception)
        {
            int depth = elementStackDepth - 1;
            if (depth < 0) depth = 0;
            elementStackDepth = depth;

            if (depth > 0)
            {
                ElementStackSavedLists saved = elementStackSavedLists.Pop();
                elementStackRectsField.SetValue(null, saved.Rects);
                elementStackRects2Field.SetValue(null, saved.Rects2);
            }

            return __exception;
        }
    }
}
