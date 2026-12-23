using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace PawnEditorUnofficialFix
{
    public static partial class UnofficialFixPatches
    {
        private static FieldInfo animalMechAgeBufferField;
        private static ConditionalWeakTable<object, Pawn> animalMechLastDrawnPawn;

        /// <summary>
        /// TabWorker_Bio_AnimalMech keeps the text displayed by its Age numeric field in the instance
        /// field ageBiologicalBuffer, and the owning TabDef keeps that worker instance for the whole
        /// session. When another Pawn is selected, ageBio is re-read from the new Pawn, but
        /// Widgets.TextFieldNumeric keeps displaying the non-null buffer containing the previous
        /// Pawn's age. Only the +/- buttons and SetAge clear that buffer, which is why the number
        /// changes after Age is edited.
        ///
        /// The humanlike Bio tab already resets its age buffers when its pawn changes. Do the same
        /// for the Animal/Mech tab, but only when the Pawn changes: partial numeric input depends
        /// on the buffer surviving while the same Pawn is being edited.
        /// </summary>
        private static void InstallAnimalMechAgeBufferPatch(Harmony harmony)
        {
            Type bioTab = AccessTools.TypeByName("PawnEditor.TabWorker_Bio_AnimalMech");
            if (bioTab == null)
                throw new TypeLoadException(
                    "PawnEditor.TabWorker_Bio_AnimalMech was not found in the loaded Pawn Editor assembly.");

            FieldInfo bufferField = AccessTools.Field(bioTab, "ageBiologicalBuffer");
            if (bufferField == null || bufferField.FieldType != typeof(string))
                throw new MissingFieldException(bioTab.FullName, "ageBiologicalBuffer");

            MethodInfo drawTab = AccessTools.Method(bioTab, "DrawTabContents", new[] { typeof(Rect), typeof(Pawn) });
            MethodInfo prefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(AnimalMechAgeBufferPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            if (drawTab == null || prefix == null)
                throw new MissingMethodException(bioTab.FullName,
                    "DrawTabContents(Rect, Pawn)/AnimalMechAgeBufferPrefix");

            animalMechAgeBufferField = bufferField;
            animalMechLastDrawnPawn = new ConditionalWeakTable<object, Pawn>();
            harmony.Patch(drawTab, prefix: new HarmonyMethod(prefix));
            Log.Message("[Pawn Editor Unofficial Fix] Installed Animal/Mech Age buffer reset on " +
                        bioTab.FullName + ".DrawTabContents");
        }

        private static void AnimalMechAgeBufferPrefix(object __instance, Pawn __1)
        {
            try
            {
                if (__instance == null || __1 == null) return;

                ConditionalWeakTable<object, Pawn> lastDrawnPawn = animalMechLastDrawnPawn;
                FieldInfo bufferField = animalMechAgeBufferField;
                if (lastDrawnPawn == null || bufferField == null) return;

                if (lastDrawnPawn.TryGetValue(__instance, out Pawn previous) && ReferenceEquals(previous, __1))
                    return;

                bufferField.SetValue(__instance, null);
                lastDrawnPawn.Remove(__instance);
                lastDrawnPawn.Add(__instance, __1);
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to reset the Animal/Mech Age buffer for the " +
                              "selected Pawn: " + ex, 0x54480008);
            }
        }

        /// <summary>
        /// Loading a Pawn Editor file overwrites the selected Pawn in place, so the worker's last-drawn
        /// Pawn is still the same reference even though its age has changed. Clear the displayed text
        /// buffer as well, so Age shows the loaded value on the next draw.
        /// </summary>
        private static void ClearAnimalMechAgeBuffers()
        {
            try
            {
                ConditionalWeakTable<object, Pawn> lastDrawnPawn = animalMechLastDrawnPawn;
                FieldInfo bufferField = animalMechAgeBufferField;
                if (lastDrawnPawn == null || bufferField == null) return;

                foreach (var pair in lastDrawnPawn)
                    bufferField.SetValue(pair.Key, null);
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to reset Animal/Mech Age buffers after load: " + ex,
                    0x54480009);
            }
        }
    }
}
