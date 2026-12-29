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
    /// Find.WindowStack.Add(new Dialog_PawnEditor_InGame()). The editor dialog has
    /// closeOnClickedOutside enabled, and the debug toolbar is an ImmediateWindow below the dialog.
    /// Pressing that button while the editor is open therefore closes the editor on mouse-down (the
    /// toolbar gets the click and WindowStack closes every closable window above it), and on
    /// mouse-up the button opens a brand-new editor. Suppress that re-open when it belongs to the
    /// same mouse click on the debug toolbar that just closed the editor, so the button works as a
    /// toggle.
    /// </summary>
    public static partial class UnofficialFixPatches
    {
        // DebugWindowsOpener.DevToolStarterOnGUI calls WindowStack.ImmediateWindow(1593759361, ...),
        // which stores the window with the negated ID. The toolbar is that ImmediateWindow.
        private const int DebugToolbarWindowId = -1593759361;

        // Incremented once per mouse press handled by WindowStack. A press on the debug toolbar
        // goes through HandleEventsHighPriority like any other click, before any window draws.
        private static int mousePressId;
        private static int editorClosedOnPressId = -1;

        // The window WindowStack is currently closing windows for, or null when it is not.
        private static Window closingClickedWindow;

        private static void InstallDevButtonTogglePatch(Harmony harmony)
        {
            MethodInfo handleEvents = AccessTools.Method(typeof(WindowStack),
                nameof(WindowStack.HandleEventsHighPriority));
            MethodInfo addWindow = AccessTools.Method(typeof(WindowStack), nameof(WindowStack.Add),
                new[] { typeof(Window) });
            MethodInfo closeClicked = AccessTools.Method(typeof(WindowStack), "CloseWindowsBecauseClicked",
                new[] { typeof(Window) });
            MethodInfo dialogPostClose = AccessTools.Method(typeof(Dialog_PawnEditor),
                nameof(Dialog_PawnEditor.PostClose));

            MethodInfo beginMousePress = typeof(UnofficialFixPatches)
                .GetMethod(nameof(BeginMousePressPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            MethodInfo suppressReopen = typeof(UnofficialFixPatches)
                .GetMethod(nameof(AddWindowPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            MethodInfo rememberClickedWindow = typeof(UnofficialFixPatches)
                .GetMethod(nameof(CloseWindowsBecauseClickedPrefix), BindingFlags.NonPublic | BindingFlags.Static);
            MethodInfo clearClickedWindow = typeof(UnofficialFixPatches)
                .GetMethod(nameof(CloseWindowsBecauseClickedPostfix), BindingFlags.NonPublic | BindingFlags.Static);
            MethodInfo rememberOutsideClose = typeof(UnofficialFixPatches)
                .GetMethod(nameof(EditorDialogPostClosePostfix), BindingFlags.NonPublic | BindingFlags.Static);

            if (handleEvents == null || beginMousePress == null)
                throw new MissingMethodException(typeof(WindowStack).FullName,
                    nameof(WindowStack.HandleEventsHighPriority) + "/BeginMousePressPrefix");
            if (addWindow == null || suppressReopen == null)
                throw new MissingMethodException(typeof(WindowStack).FullName,
                    nameof(WindowStack.Add) + "/AddWindowPrefix");
            if (closeClicked == null || rememberClickedWindow == null || clearClickedWindow == null)
                throw new MissingMethodException(typeof(WindowStack).FullName,
                    "CloseWindowsBecauseClicked/CloseWindowsBecauseClickedPrefix/Postfix");
            if (dialogPostClose == null || rememberOutsideClose == null)
                throw new MissingMethodException(typeof(Dialog_PawnEditor).FullName,
                    nameof(Dialog_PawnEditor.PostClose) + "/EditorDialogPostClosePostfix");

            harmony.Patch(handleEvents, prefix: new HarmonyMethod(beginMousePress));
            harmony.Patch(addWindow, prefix: new HarmonyMethod(suppressReopen));
            harmony.Patch(closeClicked, prefix: new HarmonyMethod(rememberClickedWindow),
                postfix: new HarmonyMethod(clearClickedWindow));
            harmony.Patch(dialogPostClose, postfix: new HarmonyMethod(rememberOutsideClose));
        }

        private static void BeginMousePressPrefix()
        {
            if (Event.current != null && Event.current.type == EventType.mouseDown)
                mousePressId++;
        }

        private static void CloseWindowsBecauseClickedPrefix(object[] __args)
        {
            // Read the argument by position (Harmony's __args) instead of relying on the game
            // assembly keeping its parameter name. Keep it for the dialog's PostClose, which runs
            // inside this call.
            closingClickedWindow = __args != null && __args.Length > 0 ? __args[0] as Window : null;
        }

        private static void CloseWindowsBecauseClickedPostfix()
        {
            closingClickedWindow = null;
        }

        private static void EditorDialogPostClosePostfix(Dialog_PawnEditor __instance)
        {
            // The debug toolbar button only opens the in-game dialog.
            if (!(__instance is Dialog_PawnEditor_InGame)) return;

            // WindowStack.CloseWindowsBecauseClicked removes the dialog while a mouse-down is being
            // handled. Only a press on the debug toolbar itself can end with its button reopening
            // the editor on the release of that same press. Other outside clicks (including the
            // pawn Edit gizmo, which also opens the editor on release) are left alone.
            if (Event.current == null || Event.current.type != EventType.mouseDown) return;
            if (closingClickedWindow == null || closingClickedWindow.ID != DebugToolbarWindowId) return;

            editorClosedOnPressId = mousePressId;
        }

        private static bool AddWindowPrefix(Window window)
        {
            if (!(window is Dialog_PawnEditor_InGame)) return true;

            bool onMouseRelease = Event.current != null && Event.current.type == EventType.mouseUp;
            bool sameClickThatClosed = editorClosedOnPressId >= 0 && editorClosedOnPressId == mousePressId;
            editorClosedOnPressId = -1;

            // The debug toolbar button acts on the mouse-up of the very press that closed the
            // dialog. Let that click end with the editor closed instead of adding it again. A
            // later click has a new press id, and opening the editor by keybind or gizmo is not
            // this toolbar click, so all of those still open normally.
            return !(onMouseRelease && sameClickThatClosed);
        }
    }
}
