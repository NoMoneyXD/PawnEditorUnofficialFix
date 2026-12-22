using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace PawnEditorUnofficialFix
{
    public static partial class UnofficialFixPatches
    {
        private const string FavoriteColorMessageKey = "PawnEditorUnofficialFix.FavoriteColorMustBePreset";
        private const string FavoriteColorEnglishMessage =
            "Favorite color has to be one of the game's preset colors. Pick a color from the palette.";

        private static FieldInfo favoriteColorPawnField;

        /// <summary>
        /// Pawn Editor 1.7's "Pick color" callback in TabWorker_Bio_Humanlike.DoLeft is compiled from:
        ///     color => pawn.story.favoriteColor.color = color
        /// favoriteColor is a reference to a shared ColorDef, and Pawn_StoryTracker saves only that
        /// reference's defName. Mutating the ColorDef changes the displayed color of every pawn using
        /// that def in the current session, while the saved XML still names the old def, so the edit
        /// disappears on reload. Replace the callback body with an assignment of a matching ColorDef.
        /// </summary>
        private static void InstallFavoriteColorPatch(Harmony harmony)
        {
            MethodInfo callback = FindFavoriteColorCallback(out FieldInfo pawnField);

            MethodInfo prefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(FavoriteColorCallbackPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            if (prefix == null)
                throw new MissingMethodException(typeof(UnofficialFixPatches).FullName, nameof(FavoriteColorCallbackPrefix));

            favoriteColorPawnField = pawnField;
            harmony.Patch(callback, prefix: new HarmonyMethod(prefix));
            Log.Message("[Pawn Editor Unofficial Fix] Installed FavoriteColor save fix on " +
                        callback.DeclaringType?.FullName + "." + callback.Name);
        }

        private static MethodInfo FindFavoriteColorCallback(out FieldInfo pawnField)
        {
            Type humanlike = AccessTools.TypeByName("PawnEditor.TabWorker_Bio_Humanlike");
            if (humanlike == null)
                throw new TypeLoadException("PawnEditor.TabWorker_Bio_Humanlike was not found in the loaded Pawn Editor assembly.");

            // The callback is a compiler-generated method on a closure that stores the edited Pawn.
            // Find it by signature instead of hard-coding the compiler's <>c__DisplayClass name.
            var candidates = new List<KeyValuePair<MethodInfo, FieldInfo>>();
            foreach (Type nested in humanlike.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (!nested.Name.Contains("DisplayClass")) continue;

                FieldInfo pawn = nested.GetField("pawn", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (pawn == null || pawn.FieldType != typeof(Pawn)) continue;

                foreach (MethodInfo method in nested.GetMethods(BindingFlags.Instance | BindingFlags.Public |
                                                                BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    ParameterInfo[] parameters = method.GetParameters();
                    if (parameters.Length == 1 && parameters[0].ParameterType == typeof(Color) &&
                        method.ReturnType == typeof(void))
                    {
                        candidates.Add(new KeyValuePair<MethodInfo, FieldInfo>(method, pawn));
                    }
                }
            }

            if (candidates.Count == 0)
                throw new MissingMethodException("Pawn Editor's favorite-color callback (single Color parameter " +
                                                 "on a closure with a Pawn field) was not found.");

            KeyValuePair<MethodInfo, FieldInfo> chosen = candidates.Find(c => c.Key.Name == "<DoLeft>b__10");
            if (chosen.Key == null)
                chosen = candidates.Find(c => c.Key.Name.StartsWith("<DoLeft>", StringComparison.Ordinal));
            if (chosen.Key == null && candidates.Count == 1)
                chosen = candidates[0];
            if (chosen.Key == null)
            {
                throw new AmbiguousMatchException("Could not identify Pawn Editor's favorite-color callback among: " +
                                                  string.Join(", ", candidates.ConvertAll(
                                                      c => c.Key.DeclaringType?.FullName + "." + c.Key.Name)));
            }

            pawnField = chosen.Value;
            return chosen.Key;
        }

        /// <summary>
        /// Runs instead of the original lambda that wrote to the shared ColorDef. Only a loaded ColorDef
        /// can be persisted in favoriteColorDef, so a custom picker color with no matching ColorDef is
        /// rejected with a message instead of being silently lost.
        /// </summary>
        private static bool FavoriteColorCallbackPrefix(object __instance, Color __0)
        {
            try
            {
                Pawn pawn = favoriteColorPawnField?.GetValue(__instance) as Pawn;
                if (pawn?.story == null) return false;

                ColorDef colorDef = FindFavoriteColorDef(__0, DefDatabase<ColorDef>.AllDefsListForReading);
                if (colorDef == null)
                {
                    Messages.Message(LocalizedFavoriteColorMessage(), MessageTypeDefOf.RejectInput, false);
                    Log.WarningOnce("[Pawn Editor Unofficial Fix] Favorite color was not changed because no loaded ColorDef " +
                                    "has RGBA(" + __0.r.ToString("0.###") + ", " + __0.g.ToString("0.###") + ", " +
                                    __0.b.ToString("0.###") + ", " + __0.a.ToString("0.###") +
                                    "). Favorite colors are saved as a ColorDef reference, so a preset/palette color is required.",
                        0x54480006);
                    return false;
                }

                pawn.story.favoriteColor = colorDef;
                return false;
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to apply the favorite color: " + ex, 0x54480007);
                // Never fall through to the original callback: it mutates a shared ColorDef.
                return false;
            }
        }

        internal static ColorDef FindFavoriteColorDef(Color color, IList<ColorDef> candidates)
        {
            if (candidates == null) return null;

            // Prefer the same ColorTypes vanilla uses for randomly generated favorite colors, but
            // still accept any other ColorDef when its color is the only match.
            ColorDef other = null;
            for (int i = 0; i < candidates.Count; i++)
            {
                ColorDef candidate = candidates[i];
                if (candidate == null || !candidate.color.IndistinguishableFrom(color)) continue;

                if (candidate.colorType == ColorType.Misc || candidate.colorType == ColorType.Ideo)
                    return candidate;
                if (other == null) other = candidate;
            }
            return other;
        }

        private static string LocalizedFavoriteColorMessage()
        {
            string text = FavoriteColorMessageKey.Translate();
            return text == FavoriteColorMessageKey ? FavoriteColorEnglishMessage : text;
        }
    }
}
