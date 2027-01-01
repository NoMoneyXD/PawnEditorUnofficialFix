# Changelog

## 1.8.1

- Fixed the automatic `UITable` refresh not working on RimWorld 1.7 (Gear > Quick actions > Repair all still did not update the HitPoints column). The 1.8.0 prefix read/wrote the private `target` field through a `FieldInfo` taken from the open generic `UITable<>`, which .NET rejects with `InvalidOperationException` ("Late bound operations cannot be performed on fields with types for which Type.ContainsGenericParameters is true"); the exception was swallowed by the once-per-key logger and the rows stayed cached. The prefix now uses the `FieldInfo` of each closed table type and invalidates the cache on every GUI pass that draws the table instead of only when `Event.current.type == Repaint`. It logs one line when it first runs ("Automatic UITable row refresh is running ...") so the player log shows whether the prefix is actually active.
- Fixed the flood of `NullReferenceException` errors after deleting a dead Pawn on a Colony map. A dead Pawn is stored inside its `Corpse`; deleting the Pawn removed it from the corpse's container but left the empty Corpse spawned on the map, so `Corpse.DynamicDrawPhaseAt`, `Corpse.GetInspectString` and the selected-pawn character tab threw every frame. The patch now destroys the empty Corpse too (detaching it from a grave/caravan/container first) and marks the colonist bar dirty, so the map and the inspect pane are clean.

## 1.8.0

- Fixed `ArgumentOutOfRangeException` from `PawnEditor.Dialog_Confirm` and `PawnLister.RemoveFromList` when deleting a Pawn. The in-game left-panel delete lambda had a post-delete `DoRecache()` postfix since 1.6.0. It ran inside `onDelete`, but Pawn Editor's confirmation callback still removes the row, and updates `sections`, using the list index captured when the dialog opened. Rebuilding the list first invalidated that index: the callback removed an unrelated living Pawn from the list (it disappeared from the editor while still being in the game), shifted the Colony/Caravan/World headings, or threw. With "Don't ask again" checked, the same exception interrupted `Dialog_Confirm.PostOpen` before it could close the dialog, so the window stayed open with the Pawn already deleted; clicking Confirm again threw from `PawnLister.RemoveFromList` (index -1). The left-panel postfix was removed; the FactionOverview/AnimalMech callbacks still recache after they have removed their own rows.
- Fixed the misaligned Colony, Caravan and World sections in the in-game left pawn list. `PawnLister.UpdateCache` adds map Pawns, then caravan Pawns, then WorldPawns' `AllPawnsAliveOrDead`. Caravan members are world pawns too, so each is offered twice. `PawnLister.AddPawn` appended a location and a section entry before the base class skipped the duplicate Pawn, so `locations` and `sections` grew faster than `pawns`, shifting every later heading and location lookup. A prefix now skips `AddPawn` for a Pawn that is already cached, keeping the three lists aligned.
- Added a universal fix for stale `UITable<T>` rows. Every `UITable<T>` used by the editor now drops its cached target before each Repaint so the original `CheckRecache` rebuilds the rows from live state once per frame; callers no longer need to call `ClearCache()` after every edit. Harmony 3 cannot patch the open generic `UITable<T>` type directly, so the patch discovers each closed `UITable<T>` target type the editor uses and installs the refresh on it. The existing open/load cache clears remain as an extra safeguard.

## 1.7.0

- Favorite colors can now be any RGBA color, not only a loaded preset. When no loaded `ColorDef` matches the picked color, the patch creates a private runtime-only `ColorDef` whose defName encodes the RGBA value. The value is parsed with vanilla `ParseHelper.FromString<Color>` and still resolved back into a runtime-only `ColorDef` when loading. A prefix on `Scribe_Defs.Look<ColorDef>` rebuilds that def when `favoriteColorDef` is read, so custom favorite colors persist across Pawn Editor XML loads and normal colony save loads, while shared preset defs are never modified. The old "preset colors only" rejection and its message key were removed. Custom colors are not added to the game's color palette.
- Added `PawnEditorUnofficialFix.csproj`: `dotnet build` now compiles the mod against RimWorld 1.7's `Assembly-CSharp.dll` and `UnityStubs.dll`, Harmony and Pawn Editor, and writes `Assemblies\PawnEditorUnofficialFix.dll` directly.

## 1.6.3

- Fixed the DevButton when an editor is already open (1.6.1 and 1.6.2 did not work). The injected button runs after `GUI.Button` consumed the release, so the event type there is `Used` rather than `MouseUp`, and the earlier mouse-press counter stopped running while the dialog was open.

## 1.6.1

- Fixed Pawn Editor's editor button in the debug toolbar when the editor is already open. The dialog closes on click-outside, so the mouse press closed the editor and the button then opened a new one on release (the editor appeared to close and reopen).

## 1.6.0

- Fixed the `Tried to discard ... whose state is -3.` warnings from Pawn Editor's Gear/Loot delete buttons. `Thing.Destroy()` already calls `Discard()` for items whose `ThingDef` has `DiscardOnDestroyed`, and Pawn Editor then called `Discard()` again. `Thing.Discard` and `Pawn.Discard` now treat an already-discarded target as a silent no-op.
- Fixed pawn deletion. Pawn Editor called `Discard()` directly on spawned pawns (state 0), despawned/world pawns (state -1) and contained pawns, which only logs `Tried to discard ... whose state is 0/-1.` and leaves the Pawn in the game (so the Faction Animal/Mech delete button appeared to do nothing). Every Pawn Editor pawn-delete entry point now prepares the Pawn the vanilla way first: remove it from its caravan/container, `Destroy(DestroyMode.Vanish)`, then remove it from `WorldPawns`; the existing `Discard()` that follows performs the normal cleanup. The in-game left-panel delete lambda and the FactionOverview/AnimalMech delete callbacks now recache the editor afterwards (`PawnEditor.DoRecache()`), so the deleted Pawn disappears from the left list and the Faction Animal/Mech page.
- Fixed `NullReferenceException` from `Pawn.Discard` → `Pawn_RelationsTracker.ClearAllRelations` → `TryRemoveDirectRelation` when deleting a Pawn whose relations were left one-sided or pointing at a Pawn with a null relations tracker (common after loading a Colony through Pawn Editor). `TryRemoveDirectRelation` and `ClearAllRelations` now tolerate missing reciprocal entries and null trackers while keeping the vanilla behaviour for consistent data.
- Fixed Pawn Editor's Copy/Paste: `Paste` destroyed the target's inventory and then copied from that empty target inventory instead of the clipboard's inventory; pasting a Pawn onto itself wiped its own gear; and the Faction Animal/Mech Paste button for animal rows cleared `mechTable` instead of `animalTable`. The patch copies from the clipboard correctly, skips self-paste, and clears the owned Gear/faction table caches after pasting. Note that Pawn Editor's clipboard only carries apparel, equipment and inventory.
- Fixed stale tables when the editor is reopened. `UITable` only invalidates when the target's `GetHashCode()` changes, and the tab workers that own `UITable` instances directly never cleared them in `Notify_Open` (unlike `TabWorker_Table<T>`): `TabWorker_Gear` (Apparel, Equipment, Possessions) and the faction pages `TabWorker_EquipmentLoot`, `TabWorker_AnimalMech` and `TabWorker_FactionSettlements`. The patch clears every table owned by those workers whenever Pawn Editor announces that its dialog opened.
- Fixed the editor not refreshing after loading a file, especially a Colony. The old post-load fix ran at `ScribeLoader.FinalizeLoading`, before `Map.FinalizeLoading` spawned the loaded Things and Pawns, and it did not rebuild `ColonyInventory` (the in-game item list), the left pawn list or the faction overview tables. Deleting a stale row then logged `Tried to destroy already-destroyed thing ...`, `Tried to discard ... whose state is ...` and `Thing was not found in near, far, or starting things.` The refresh now runs after the whole Pawn Editor load has finished: it rebuilds `ColonyInventory` in game, calls `PawnEditor.DoRecache()`, clears every table cache and resets the Animal/Mech Age buffer.
- Fixed the in-game Items tab delete button. It destroyed the row's Thing but only cleared the table caches; `ColonyInventory` still listed the destroyed Thing, so the row came back and deleting it again logged `Tried to destroy already-destroyed thing ...`, `Tried to discard ... whose state is ...` and `Thing was not found in near, far, or starting things.`. It also looked every deleted Thing up in the pregame starting lists and logged the "not found" error for valid in-game items. The replacement delete action ignores already-destroyed rows, updates the starting lists only for Things that are in them, and rebuilds `ColonyInventory` after an in-game delete.
- Moved the `UITable` cache-refresh patches out of `ThoughtFixPatches.cs` into a dedicated `TableCachePatches.cs`. Thought row deletion remains in `ThoughtFixPatches.cs`.

## 1.5.2

- Extended the Ideology role guard to every condition checked by vanilla `Precept_Role.ValidatePawn`. Assigning a role to a dead/destroyed pawn, a player-faction pawn that is not a free non-slave colonist, or a pawn that does not meet the role's requirements now shows an explanation and is skipped instead of logging `Invalid pawn assigned to ... role`.
- Removed the English fallback message constants and helper methods from the role, Animal/Mech age-limit, and favorite-color patches. Messages now come only from the mod's keyed translation files, so update the whole mod folder rather than replacing only the DLL.

## 1.5.1

- Fixed `Invalid pawn assigned to ... role` when choosing an Ideology role for a pawn with No Faction. Pawn Editor still shows the Role menu, but clicking a role now explains that vanilla requires a faction and leaves the pawn unchanged.

## 1.5.0

- Added the No Faction category restriction: choosing No Faction now forces the Humanlike category, and the Animals and Mechs entries in the left category dropdown are disabled while No Faction is active.
- Fixed a NullReferenceException in `Precept_RoleSingle.Notify_MemberChangedFaction` when changing the faction of a factionless pawn that holds an Ideology role.

## 1.4.0

- Added the Animal/Mech Age display fix: The buffer is now reset when the tab is drawn for a different pawn, while partial input for the same pawn is preserved. Loading a Pawn Editor file also resets the buffer.
- Animal/Mech ages below 0 are now set back to 0 with a notification.

## 1.3.0

- Fixed `favoriteColor` edits reverting after a save reload or game restart, the startup log now explicitly reports whether the FavoriteColor fix was installed.

## 1.2.0

- Added the Thought-row deletion fix: each Delete button now removes the Thought group belonging to the clicked row instead of the shared static final group.
- Added table cache invalidation after Pawn Editor finishes loading a file, so Thoughts and other tab contents refresh without switching pawns.

## 1.1.0

- Fixed missing ideo / randomized certainty during load by providing the loading pawn as fallback for `__FACTIONIDEO` and `__CURRENTPAWN`.

## 1.0.0

- Fixed reference save/load on RimWorld 1.7 / Harmony 3 by applying Pawn Editor's interceptor to every `Scribe_References.Look<T>()` instantiation.
