using System;
using System.Reflection;
using HarmonyLib;
using PawnEditor;
using UnityEngine;
using Verse;

namespace PawnEditorUnofficialFix
{
    /// <summary>
    /// Pawn Editor adds its own button to DebugWindowsOpener.DrawButtons that unconditionally calls
    /// Find.WindowStack.Add(new Dialog_PawnEditor_InGame()). Both editor dialogs
    /// (Dialog_PawnEditor_Pregame in the starting-pawn Character Editor and
    /// Dialog_PawnEditor_InGame in game) enable closeOnClickedOutside, and the debug toolbar is an
    /// ImmediateWindow below them. Pressing that button while an editor is open therefore closes
    /// the editor on mouse-down (WindowStack closes every closable window above the clicked window),
    /// and on mouse-up the button opens a brand-new editor.
    ///
    /// The button's action runs after GUI.Button consumed the release event, so Event.current.type
    /// is EventType.Used there, not MouseUp. Record the closing press in the mouse-down path
    /// (CloseWindowsBecauseClicked) instead of identifying the release, and suppress the next Add
    /// of the in-game editor if it arrives on that same click release.
    /// </summary>
    public static partial class UnofficialFixPatches
    {
        // DebugWindowsOpener.DevToolStarterOnGUI calls WindowStack.ImmediateWindow(1593759361, ...),
        // which stores the window with the negated ID. The toolbar is that ImmediateWindow.
        private const int DebugToolbarWindowId = -1593759361;

        // True from a mouse press on the debug toolbar that closes an open editor until the next
        // mouse press or until the in-game editor is added again.
        private static bool editorClosedByToolbarPress;

        private static void InstallDevButtonTogglePatch(Harmony harmony)
        {
            MethodInfo addWindow = AccessTools.Method(typeof(WindowStack), nameof(WindowStack.Add),
                new[] { typeof(Window) });
            MethodInfo closeClicked = AccessTools.Method(typeof(WindowStack), "CloseWindowsBecauseClicked",
                new[] { typeof(Window) });

            MethodInfo suppressReopen = typeof(UnofficialFixPatches)
                .GetMethod(nameof(AddWindowPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            MethodInfo rememberEditorClose = typeof(UnofficialFixPatches)
                .GetMethod(nameof(CloseWindowsBecauseClickedPrefix), BindingFlags.NonPublic | BindingFlags.Static);

            if (addWindow == null || suppressReopen == null)
                throw new MissingMethodException(typeof(WindowStack).FullName,
                    nameof(WindowStack.Add) + "/AddWindowPrefix");
            if (closeClicked == null || rememberEditorClose == null)
                throw new MissingMethodException(typeof(WindowStack).FullName,
                    "CloseWindowsBecauseClicked/CloseWindowsBecauseClickedPrefix");

            harmony.Patch(addWindow, prefix: new HarmonyMethod(suppressReopen));
            harmony.Patch(closeClicked, prefix: new HarmonyMethod(rememberEditorClose));
        }

        private static void CloseWindowsBecauseClickedPrefix(object[] __args, WindowStack __instance)
        {
            if (Event.current == null || Event.current.type != EventType.mouseDown) return;

            // WindowStack calls CloseWindowsBecauseClicked once for every mouse press: with the
            // clicked window from Notify_ClickedInsideWindow, or with null from
            // HandleEventsHighPriority when the press is outside every window. A new press
            // therefore invalidates any pending state from an earlier press (for example a press
            // on the DevButton whose release landed elsewhere).
            editorClosedByToolbarPress = false;

            Window clicked = __args != null && __args.Length > 0 ? __args[0] as Window : null;
            if (clicked == null || clicked.ID != DebugToolbarWindowId) return;

            // Both editor dialogs derive from Dialog_PawnEditor and sit above the GameUI toolbar,
            // so the original call is about to remove the open editor. WindowOfType reads the
            // live stack, before the original method runs.
            if (__instance.WindowOfType<Dialog_PawnEditor>() == null) return;

            editorClosedByToolbarPress = true;
        }

        private static bool AddWindowPrefix(Window window)
        {
            if (!(window is Dialog_PawnEditor_InGame)) return true;

            bool pending = editorClosedByToolbarPress;
            editorClosedByToolbarPress = false;
            if (!pending) return true;

            // The injected button acts after GUI.Button consumed the release: the event type is
            // Used (MouseUp is accepted too in case the engine reports the unconsumed event).
            // Opening the editor by keybind arrives as KeyDown, and any other click has already
            // cleared the pending state with its own mouse-down, so neither is suppressed.
            Event current = Event.current;
            bool onClickRelease = current != null &&
                                  (current.type == EventType.Used || current.type == EventType.mouseUp);
            return !onClickRelease;
        }
    }
}
