using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace PawnEditorUnofficialFix
{
    public static partial class UnofficialFixPatches
    {
        private const string AgeCannotBeNegativeMessageKey = "PawnEditorUnofficialFix.AgeCannotBeNegative";
        private const string AgeCannotBeNegativeEnglishMessage = "Age cannot be negative. It has been set back to 0.";

        /// <summary>
        /// TabWorker_Bio_AnimalMech.DrawTabContents calls the private SetAge(pawn, age) helper for the
        /// -/+ buttons and typed values. The left button decrements ageBio without a lower bound, and
        /// SetAge stores a negative value in Pawn_AgeTracker, which later logs
        /// "Tried to calculate period for negative ticks".
        ///
        /// Change the argument passed to SetAge to 0 when it is negative, and notify the player.
        /// The original SetAge then writes 0 and clears the Age input buffer as usual.
        /// </summary>
        private static void InstallAnimalMechAgeLimitPatch(Harmony harmony)
        {
            Type bioTab = AccessTools.TypeByName("PawnEditor.TabWorker_Bio_AnimalMech");
            if (bioTab == null)
                throw new TypeLoadException(
                    "PawnEditor.TabWorker_Bio_AnimalMech was not found in the loaded Pawn Editor assembly.");

            MethodInfo setAge = AccessTools.Method(bioTab, "SetAge", new[] { typeof(Pawn), typeof(float) });
            MethodInfo prefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(AnimalMechAgeLimitPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            if (setAge == null || prefix == null)
                throw new MissingMethodException(bioTab.FullName, "SetAge(Pawn, float)/AnimalMechAgeLimitPrefix");

            harmony.Patch(setAge, prefix: new HarmonyMethod(prefix));
            Log.Message("[Pawn Editor Unofficial Fix] Installed Animal/Mech negative age limit on " +
                        bioTab.FullName + ".SetAge");
        }

        private static void AnimalMechAgeLimitPrefix(ref float __1)
        {
            try
            {
                if (__1 >= 0f) return;

                __1 = 0f;
                Messages.Message(LocalizedAgeCannotBeNegativeMessage(), MessageTypeDefOf.RejectInput, false);
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to clamp a negative Animal/Mech age to 0: " + ex,
                    0x5448000A);
            }
        }

        private static string LocalizedAgeCannotBeNegativeMessage()
        {
            string text = AgeCannotBeNegativeMessageKey.Translate();
            return text == AgeCannotBeNegativeMessageKey ? AgeCannotBeNegativeEnglishMessage : text;
        }
    }
}
