## 1.9.1

- Fixed removing a Trait sometimes throwing `ArgumentOutOfRangeException` and interrupting the Pawn Editor window. Trait removal and its points recalculation are now deferred until the left panel has finished drawing.

## 1.9.0

- Fixed the repeated `NullReferenceException` when choosing No Faction in a colony that contains factionless mechanoids or other unnamed Pawns. Now contains only named humanlike Pawns,.
- Fixed the Health tab Hediffs without a state icon drawing a null texture.

## 1.8.1

- Fixed automatic table refresh. The 1.8.0 implementation did not work reliably.
- Fixed the recurring errors after deleting a dead Pawn by removing the empty corpse as well.
- Aligned the assembly version metadata with the mod version 1.8.1.

## 1.8.0

- Fixed deletion removing the wrong Pawn from the editor list, throwing an `ArgumentOutOfRangeException`, or leaving the confirmation dialog open when "Don't ask again" was checked.
- Fixed Colony, Caravan and World headings becoming misaligned when caravan members were also listed as world Pawns.
- Added automatic table refresh for in-place edits.

## 1.7.0

- Favorite colors can now be any RGBA value, not only loaded presets, and persist in Pawn Editor files and normal colony saves.
- Added `PawnEditorUnofficialFix.csproj`, so `dotnet build` compiles the mod and writes the DLL directly into `Assemblies`.

## 1.6.3

- Fixed the DevButton closing and immediately reopening an already-open editor. This replaces the unsuccessful 1.6.1 and 1.6.2 attempts.

## 1.6.1

- Added a first fix for the DevButton reopening an already-open editor.

## 1.6.0

- Fixed Pawn deletion for spawned, despawned/world and contained Pawns, so they are actually destroyed and cleaned up. Faction pages refresh after their delete buttons are used.
- Fixed deletion throwing a `NullReferenceException` when relationships were one-sided or pointed at a Pawn with no relation tracker.
- Fixed Items tab deletion leaving destroyed rows in the list and logging false "Thing was not found" errors.
- Fixed repeated Discard warnings when Gear or Equipment/Loot deletion tried to discard an item that had already been discarded.
- Fixed Copy/Paste never restoring possessions, wiping the Pawn's gear when pasted onto itself, and failing to refresh the Animal/Mech animal table.
- Fixed editor tables showing stale rows after the editor was reopened or a file load had completed. Loading now refreshes the item snapshot, left Pawn list, faction overview and Animal/Mech Age buffer.

## 1.5.2

- Extended the role assignment guard to all conditions checked by vanilla, including dead or destroyed Pawns, Pawns who are not free non-slave colonists, and Pawns who do not meet the role's requirements.
- Role, age and favorite-color notifications now come only from the mod's keyed translation files.

## 1.5.1

- Blocked assigning an Ideology role to a Pawn with No Faction and showed the reason instead of logging an invalid-role error.

## 1.5.0

- Choosing No Faction now keeps the Human category selected and disables the Animals and Mechs options.
- Fixed a `NullReferenceException` when changing the faction of a factionless Pawn who held an Ideology role.

## 1.4.0

- Fixed the Animal/Mech Age field showing the previous Pawn's value after switching Pawns.
- Negative Animal/Mech ages are now set to 0 with a notification.

## 1.3.0

- Favorite-color edits now persist after saving and reloading and no longer modify the shared `ColorDef` used by other Pawns.

## 1.2.0

- Fixed Thought row deletion removing the last group instead of the selected row's group.
- Added table cache invalidation after Pawn Editor finished loading a file, so thoughts and other tab contents refresh without changing Pawns.

## 1.1.0

- Fixed missing or randomized ideology certainty when loading a Pawn through Pawn Editor.

## 1.0.0

- Fixed Pawn Editor reference save/load on RimWorld 1.7 and Harmony 3, covering every `Scribe_References.Look<T>` instantiation.
