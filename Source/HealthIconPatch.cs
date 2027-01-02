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
        private static FieldInfo healthIconHediffField;
        private static bool healthIconErrorLogged;

        /// <summary>
        /// Pawn Editor's Health tab builds a compiler-generated drawer for the icon column of every
        /// visible Hediff. When the Hediff is not bleeding it unconditionally calls GUI.DrawTexture
        /// with hediff.StateIcon.texture. Hediff.StateIcon is TextureAndColor.None for any Hediff
        /// (including modded Hediffs) without a state icon, so the editor passes a null texture and
        /// Unity logs "null texture passed to GUI.DrawTexture" for every such row on every GUI
        /// pass. With several icon-less Hediffs this alone can reach RimWorld's message limit.
        ///
        /// Prefix the drawer itself and skip it when a non-bleeding Hediff has no state icon, which
        /// is the same rule vanilla HealthCardUtility applies before drawing. Bleeding Hediffs keep
        /// their bleeding icon and Hediffs with an icon are drawn exactly as before.
        /// </summary>
        private static void InstallHealthIconPatch(Harmony harmony)
        {
            MethodInfo drawer = FindHealthIconDrawer(out FieldInfo hediffField);

            MethodInfo prefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(HealthIconDrawerPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            if (prefix == null)
                throw new MissingMethodException(typeof(UnofficialFixPatches).FullName, nameof(HealthIconDrawerPrefix));

            healthIconHediffField = hediffField;
            harmony.Patch(drawer, prefix: new HarmonyMethod(prefix));
            Log.Message("[Pawn Editor Unofficial Fix] Installed the Health tab icon guard on " +
                        drawer.DeclaringType?.FullName + "." + drawer.Name);
        }

        /// <summary>
        /// Find the compiler-generated icon drawer of TabWorker_Health.GetRows. It is the closure
        /// method that takes one Rect and calls UnityEngine.GUI.DrawTexture. Looking for that call
        /// keeps the lookup independent of the compiler's b__ numbering and DisplayClass names.
        /// </summary>
        private static MethodInfo FindHealthIconDrawer(out FieldInfo hediffField)
        {
            var candidates = new List<KeyValuePair<MethodInfo, FieldInfo>>();
            var drawingCandidates = new List<KeyValuePair<MethodInfo, FieldInfo>>();

            foreach (Type nested in typeof(TabWorker_Health).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (nested.Name.IndexOf("DisplayClass", StringComparison.Ordinal) < 0) continue;

                FieldInfo hediff = nested.GetField("hediff", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (hediff == null || hediff.FieldType != typeof(Hediff)) continue;

                foreach (MethodInfo method in nested.GetMethods(BindingFlags.Instance | BindingFlags.Public |
                                                                BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (method.Name.IndexOf("GetRows", StringComparison.Ordinal) < 0) continue;
                    if (method.ReturnType != typeof(void)) continue;

                    ParameterInfo[] parameters = method.GetParameters();
                    if (parameters.Length != 1) continue;
                    if (parameters[0].ParameterType.FullName != "UnityEngine.Rect") continue;

                    var candidate = new KeyValuePair<MethodInfo, FieldInfo>(method, hediff);
                    candidates.Add(candidate);
                    if (MethodCallsGuiDrawTexture(method)) drawingCandidates.Add(candidate);
                }
            }

            if (candidates.Count == 0)
                throw new MissingMethodException("Pawn Editor's Health icon drawer (a GetRows closure method " +
                                                 "taking Rect on a closure with a Hediff field) was not found.");

            // Prefer the method whose IL really calls GUI.DrawTexture. If token resolution is
            // unavailable on this runtime, fall back to the compiler's icon method name.
            KeyValuePair<MethodInfo, FieldInfo> chosen = drawingCandidates.Find(c =>
                c.Key.Name.IndexOf("<GetRows>b__0", StringComparison.Ordinal) >= 0);
            if (chosen.Key == null && drawingCandidates.Count > 0) chosen = drawingCandidates[0];
            if (chosen.Key == null)
            {
                chosen = candidates.Find(c =>
                    c.Key.Name.IndexOf("<GetRows>b__0", StringComparison.Ordinal) >= 0);
            }
            if (chosen.Key == null && candidates.Count == 1) chosen = candidates[0];
            if (chosen.Key == null)
                throw new AmbiguousMatchException("Could not identify Pawn Editor's Health icon drawer among: " +
                                                  string.Join(", ", candidates.ConvertAll(
                                                      c => c.Key.DeclaringType?.FullName + "." + c.Key.Name)));

            hediffField = chosen.Value;
            return chosen.Key;
        }

        /// <summary>
        /// Scans a method body for a call/callvirt whose target resolves to a GUI.DrawTexture
        /// method. Resolution is best-effort: operands of other instructions are skipped by the
        /// runtime resolver (invalid tokens throw and are ignored).
        /// </summary>
        private static bool MethodCallsGuiDrawTexture(MethodInfo method)
        {
            MethodBody body;
            try
            {
                body = method.GetMethodBody();
            }
            catch
            {
                return false;
            }

            byte[] il = body?.GetILAsByteArray();
            if (il == null) return false;

            Type[] typeArguments = method.DeclaringType?.GetGenericArguments();
            Type[] methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
            for (int i = 0; i + 4 < il.Length; i++)
            {
                if (il[i] != 0x28 && il[i] != 0x6F) continue;

                int token = BitConverter.ToInt32(il, i + 1);
                try
                {
                    MethodBase called = method.Module.ResolveMethod(token, typeArguments, methodArguments);
                    if (called != null && called.Name == "DrawTexture" &&
                        called.DeclaringType?.Name == "GUI")
                        return true;
                }
                catch
                {
                    // Not a valid method token at this byte position; keep scanning.
                }
            }

            return false;
        }

        /// <summary>
        /// Runs before Pawn Editor's Health icon drawer. The non-bleeding branch reads
        /// hediff.StateIcon and draws its texture without checking HasValue. Skip only that branch
        /// when there is no icon; every other case keeps the original drawer untouched.
        /// </summary>
        private static bool HealthIconDrawerPrefix(object __instance)
        {
            try
            {
                FieldInfo hediffField = healthIconHediffField;
                if (hediffField == null || __instance == null) return true;

                if (!(hediffField.GetValue(__instance) is Hediff hediff) || hediff.Bleeding) return true;
                return hediff.StateIcon.HasValue;
            }
            catch (Exception ex)
            {
                if (healthIconErrorLogged) return true;
                healthIconErrorLogged = true;
                Log.Error("[Pawn Editor Unofficial Fix] Failed to guard a Health tab icon: " + ex);
                return true;
            }
        }
    }
}
