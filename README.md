# Pawn Editor Unofficial Fix

Made by DeepSeek-V4.1-Flash-1214.

An unofficial Harmony bug-fix patch for [Pawn Editor](https://steamcommunity.com/sharedfiles/filedetails/?id=3219801790) on RimWorld 1.7.

> It does not modify Pawn Editor, and it is not affiliated with or endorsed by the Pawn Editor authors.

[中文](README.zh-hans.md) | [Detailed fix index (Chinese)](FIXED.md)

## Fixes

### Saving and loading

- **Pawn references**: factions, ideologies, policies, relations and social thoughts saved by Pawn Editor load as real objects instead of bare LoadIDs or null references.
- **Ideo certainty**: a Pawn loaded through Pawn Editor keeps its faction's ideology and certainty instead of receiving a random fallback.
- **Favorite color**: favorite-color edits persist in Pawn Editor files and normal colony saves. Any RGBA color can be chosen, shared `ColorDef` objects are no longer modified, and custom colors written by 1.7.0 still load.

### Editor UI and lists

- **Thought deletion**: each row's Delete button removes that row's own thought group.
- **Trait deletion**: the removal is now applied after the left panel finishes drawing, so it no longer interrupts the Pawn Editor window.
- **Reopened editors**: Gear, Equipment & Scattered Loot, Animal/Mech, Settlements and other tables show current rows when the editor is opened again.
- **In-place edits**: table rows update after changes immediately.
- **File loads**: loading a Pawn or a Colony refreshes the item snapshot, left Pawn list, faction overview, thoughts, gear and Animal/Mech Age field after the whole load has finished.
- **Pawn list**: Colony, Caravan and World sections stay aligned when caravan members are also world Pawns.
- **Animal/Mech Age**: switching Pawns shows the selected Pawn's age rather than the previous Pawn's buffered value.
- **Negative age**: ages below zero are set to 0 with a notification.
- **No Faction**: the Human category stays selected, and the Animals and Mechs category options are disabled. No Faction list now contains only named humanlike Pawns.
- **Health icons**: Hediffs without a state icon no longer flood the log with warnings.
- **DevButton**: clicking the debug toolbar button while an editor is open closes it without immediately reopening it.

### Deletion and cleanup

- **Items tab**: deleting an item removes it from the list and no longer logs false "Thing was not found" errors.
- **Repeated Discard warnings**: Gear and Equipment/Loot deletion no longer logs a second Discard attempt for items that were already discarded.
- **Pawn deletion**: spawned, despawned/world and contained Pawns are now deleted properly. Faction pages refresh, and deleting a dead Pawn also removes its empty corpse instead of leaving a source of recurring errors.
- **Delete confirmation**: deletion no longer removes an unrelated Pawn, throws from the confirmation callback, or leaves the dialog open when "Don't ask again" is checked.
- **Broken relations**: deleting a Pawn with one-sided relations or missing relation trackers no longer throws a `NullReferenceException`.

### Ideology roles

- **Changing faction**: a factionless Pawn holding an Ideology role can change faction without a `NullReferenceException` leaving the editor stuck on No Faction.
- **Invalid assignments**: Pawn Editor reuses vanilla role validation, shows the reason a Pawn cannot take a role, and skips the assignment instead of logging an invalid-role error.

### Copy/Paste

- **Gear clipboard**: Copy/Paste now restores possessions, skips pasting a Pawn onto itself, and refreshes the Animal/Mech animal table. Pawn Editor's clipboard contains apparel, equipment and inventory only; it does not copy traits, genes or skills.

For the version in which each fix first appeared, its current source file, patch installer and Harmony target method, see [FIXED.md](FIXED.md).

## Requirements and load order

- [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077) (`brrainz.harmony`)
- Core and DLCs
- [Pawn Editor](https://steamcommunity.com/sharedfiles/filedetails/?id=3219801790) (`ISOREX.PawnEditor`)
- **Pawn Editor Unofficial Fix**

Place this mod below Pawn Editor.

## Installation

Extract the `PawnEditorUnofficialFix` folder from the archive into `RimWorld/Mods/`, enable it, and place it below Pawn Editor.

## Notes

- The mod has no settings and adds no content.
- Existing Pawn Editor 1.6 inline XML files remain compatible.
- Pawn files saved while the 1.7 reference bug was active contain only LoadIDs and lack the referenced object data. Save those Pawns again after applying this patch.
- A favorite-color edit made with an older Pawn Editor or an earlier version of this patch was never written as a new color; the saved file still names the old color definition. After updating to 1.3.0, pick the wanted color once more and save the Pawn again.
- A custom favorite color is stored as RGBA text in the `ColorDef` reference. Loading it requires this patch; without it, RimWorld logs a missing `ColorDef` reference and the favorite color becomes empty. Preset colors keep using their normal def names.
- At startup the patch logs whether each optional fix was installed, using the prefix `[Pawn Editor Unofficial Fix]`.

## Build

Requires the .NET 10 SDK, RimWorld 1.7's `Assembly-CSharp.dll` and `UnityStubs.dll` at the game root, Harmony 3's `0Harmony.dll`, and Pawn Editor 1.7's `PawnEditor.dll`.

From the repository root:

```powershell
dotnet build PawnEditorUnofficialFix.csproj
```

The project writes `Assemblies\PawnEditorUnofficialFix.dll`. Default reference paths are set in the csproj; override them with `-p:RimWorldDir=...`, `-p:WorkshopDir=...`, `-p:HarmonyDll=...` or `-p:PawnEditorDll=...` if your install locations differ.
