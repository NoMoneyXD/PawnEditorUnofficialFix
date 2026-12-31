using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Xml;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace PawnEditorUnofficialFix
{
    public static partial class UnofficialFixPatches
    {
        /// <summary>
        /// Pawn Editor's favorite-color callback writes the picked color into the shared
        /// ColorDef.color. Pawn_StoryTracker, however, persists only the ColorDef reference
        /// (favoriteColorDef), so that edit changes every pawn using the def for the rest of the
        /// session and is lost after reload. The callback is replaced with an assignment to
        /// pawn.story.favoriteColor: a matching loaded preset when one exists, otherwise a
        /// runtime-only ColorDef whose defName is the color's RGBA text.
        ///
        /// The synthetic def stays out of DefDatabase so it never appears in the picker palette
        /// or in vanilla random favorite-color selection. Its defName is persisted by the normal
        /// Scribe_Defs.Look path, and Scribe_Defs.Look resolves it back to a ColorDef on load
        /// (both for Pawn Editor files and for normal colony saves). Because UnityEngine.Color's
        /// ToString format is "RGBA(r, g, b, a)" with three decimals, this is the same text that
        /// Scribe_Values writes for Pawn Editor's hairColor, skinColorOverride and apparel color:
        ///     <favoriteColorDef>RGBA(1.000, 0.000, 0.012, 1.000)</favoriteColorDef>
        /// Files from 1.7.0 that used the old PawnEditorUnofficialFix_FavoriteColor_RGBA_* hex
        /// defName are still recognized and rewritten in the RGBA form on the next save.
        /// </summary>
        private const string LegacyCustomFavoriteColorDefPrefix = "PawnEditorUnofficialFix_FavoriteColor_RGBA_";
        private const int LegacyCustomFavoriteColorHexLength = 16; // 4 channels x 4 hex digits (16 bits each).

        private static FieldInfo favoriteColorPawnField;

        private static readonly Dictionary<string, ColorDef> customFavoriteColorDefs =
            new Dictionary<string, ColorDef>(StringComparer.Ordinal);

        private static void InstallFavoriteColorPatch(Harmony harmony)
        {
            MethodInfo callback = FindFavoriteColorCallback(out FieldInfo pawnField);

            MethodInfo prefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(FavoriteColorCallbackPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            if (prefix == null)
                throw new MissingMethodException(typeof(UnofficialFixPatches).FullName, nameof(FavoriteColorCallbackPrefix));

            MethodInfo defLookDefinition = typeof(Scribe_Defs)
                .GetMethods(BindingFlags.Public | BindingFlags.Static)
                .SingleOrDefault(method =>
                {
                    if (method.Name != nameof(Scribe_Defs.Look) || !method.IsGenericMethodDefinition) return false;
                    ParameterInfo[] parameters = method.GetParameters();
                    return parameters.Length == 2 && parameters[0].ParameterType.IsByRef &&
                           parameters[1].ParameterType == typeof(string);
                });
            if (defLookDefinition == null)
                throw new MissingMethodException(typeof(Scribe_Defs).FullName,
                    nameof(Scribe_Defs.Look) + "<T>(ref T, string)");

            // Harmony 3's open-generic + generic-prefix combination is not reliable on RimWorld 1.7's
            // runtime. Patch the exact closed instantiation that Pawn_StoryTracker calls instead.
            MethodInfo defLook = defLookDefinition.MakeGenericMethod(typeof(ColorDef));

            MethodInfo defLookPrefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(FavoriteColorDefLookPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            if (defLookPrefix == null)
                throw new MissingMethodException(typeof(UnofficialFixPatches).FullName,
                    nameof(FavoriteColorDefLookPrefix));

            favoriteColorPawnField = pawnField;
            harmony.Patch(callback, prefix: new HarmonyMethod(prefix));
            harmony.Patch(defLook, prefix: new HarmonyMethod(defLookPrefix));
            Log.Message("[Pawn Editor Unofficial Fix] Installed FavoriteColor save fix on " +
                        callback.DeclaringType?.FullName + "." + callback.Name +
                        " and custom favorite-color resolving on Scribe_Defs.Look<ColorDef>");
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
        /// Runs instead of Pawn Editor's lambda. Any RGBA value is accepted: a loaded ColorDef is
        /// preferred when its color matches, otherwise a private synthetic ColorDef is created.
        /// </summary>
        private static bool FavoriteColorCallbackPrefix(object __instance, Color __0)
        {
            try
            {
                Pawn pawn = favoriteColorPawnField?.GetValue(__instance) as Pawn;
                if (pawn?.story == null) return false;

                ColorDef colorDef = FindFavoriteColorDef(__0, DefDatabase<ColorDef>.AllDefsListForReading);
                if (colorDef == null)
                    colorDef = GetOrCreateCustomFavoriteColorDef(CustomFavoriteColorDefNameFor(__0));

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

        /// <summary>
        /// Scribe_Defs.Look&lt;ColorDef&gt; is the path Pawn_StoryTracker uses for favoriteColorDef.
        /// For a custom favorite color the XML holds the RGBA text as the def reference, so recreate
        /// a ColorDef from that text before the original resolution can report a missing def.
        /// Only the ColorDef instantiation is patched; all other def types are unaffected.
        /// </summary>
        private static bool FavoriteColorDefLookPrefix(ref ColorDef value, string label)
        {
            if (Scribe.mode != LoadSaveMode.LoadingVars) return true;

            XmlNode node = Scribe.loader.curXmlParent?[label];
            if (node == null) return true;

            string defName = node.InnerText;
            if (!TryParseCustomFavoriteColorDefName(defName, out _)) return true;

            // If a real ColorDef with this name exists (a mod or a later version of this fix added
            // it), let the original resolution handle it as usual.
            if (DefDatabase<ColorDef>.GetNamedSilentFail(defName) != null) return true;

            value = GetOrCreateCustomFavoriteColorDef(defName);
            return false;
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

        private static ColorDef GetOrCreateCustomFavoriteColorDef(string defName)
        {
            // Only reached for names produced by CustomFavoriteColorDefNameFor or parsed by
            // TryParseCustomFavoriteColorDefName, so the color can always be decoded.
            if (!TryParseCustomFavoriteColorDefName(defName, out Color color))
                throw new FormatException("Not a custom favorite-color defName: " + defName);

            // Always use the canonical RGBA text as the defName. A color loaded from the legacy
            // 1.7.0 hex format is therefore rewritten in the RGBA format the next time it is saved.
            string canonicalDefName = CustomFavoriteColorDefNameFor(color);
            if (customFavoriteColorDefs.TryGetValue(canonicalDefName, out ColorDef cached) && cached != null)
                return cached;

            if (!TryParseCustomFavoriteColorDefName(canonicalDefName, out Color canonicalColor))
                throw new FormatException("Cannot decode the RGBA text for " + canonicalDefName);

            ColorDef existing = DefDatabase<ColorDef>.GetNamedSilentFail(canonicalDefName);
            if (existing != null)
            {
                customFavoriteColorDefs[canonicalDefName] = existing;
                return existing;
            }

            ColorDef def = new ColorDef
            {
                defName = canonicalDefName,
                // ColorDef.label is shown as {COLOR} in vanilla's FavoriteColorTooltip.
                label = canonicalDefName,
                description = string.Empty,
                color = canonicalColor,
                colorType = ColorType.Misc,
                displayOrder = int.MaxValue,
                displayInStylingStationUI = false,
                randomlyPickable = false
            };
            def.ResolveDefNameHash();

            customFavoriteColorDefs[canonicalDefName] = def;
            return def;
        }

        /// <summary>
        /// Exactly what Scribe_Values.Look&lt;Color&gt; writes for hairColor, skinColorOverride and
        /// apparel colors: "RGBA(r, g, b, a)" with three decimal digits per channel.
        /// </summary>
        private static string CustomFavoriteColorDefNameFor(Color color)
        {
            return color.ToString();
        }

        private static bool TryParseCustomFavoriteColorDefName(string defName, out Color color)
        {
            color = default(Color);
            if (TryParseRgbaColorDefName(defName, out color)) return true;
            return TryParseLegacyHexColorDefName(defName, out color);
        }

        private static bool TryParseRgbaColorDefName(string defName, out Color color)
        {
            color = default(Color);
            const string prefix = "RGBA(";
            if (defName == null || !defName.StartsWith(prefix, StringComparison.Ordinal) ||
                !defName.EndsWith(")", StringComparison.Ordinal))
                return false;

            int innerLength = defName.Length - prefix.Length - 1;
            if (innerLength <= 0) return false;
            string[] parts = defName.Substring(prefix.Length, innerLength).Split(',');
            if (parts.Length != 4) return false;
            for (int i = 0; i < parts.Length; i++)
            {
                if (!float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float channel) ||
                    float.IsNaN(channel) || float.IsInfinity(channel))
                    return false;
            }

            try
            {
                // Use the same parser Scribe uses for hairColor / skinColorOverride / apparel color.
                color = ParseHelper.FromString<Color>(defName);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool TryParseLegacyHexColorDefName(string defName, out Color color)
        {
            color = default(Color);
            if (defName == null || !defName.StartsWith(LegacyCustomFavoriteColorDefPrefix, StringComparison.Ordinal))
                return false;

            string hex = defName.Substring(LegacyCustomFavoriteColorDefPrefix.Length);
            if (hex.Length != LegacyCustomFavoriteColorHexLength) return false;
            if (!ulong.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong packed))
                return false;

            ushort r = (ushort)(packed >> 48);
            ushort g = (ushort)(packed >> 32);
            ushort b = (ushort)(packed >> 16);
            ushort a = (ushort)packed;
            color = new Color(r / 65535f, g / 65535f, b / 65535f, a / 65535f);
            return true;
        }
    }
}
