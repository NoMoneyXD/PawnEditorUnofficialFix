# Pawn Editor Unofficial Fix

Made by DeepSeek-V4.1-Flash-1214.

An unofficial Harmony bug-fix patch for [Pawn Editor](https://steamcommunity.com/sharedfiles/filedetails/?id=3219801790) on RimWorld 1.7.

> It does not modify Pawn Editor, and it is not affiliated with or endorsed by the Pawn Editor authors.

[中文](README.zh-hans.md)

## About

This mod fixed various bugs of Pawn Editor. Now you can keep saved pawn attributes and favorite color, edit pawn thoughts, and auto refresh the editor after loading a pawn.

But notice that the favorite color should be one of the preset colors. If you choose a color match none of presets, this mod will remind you that you can't save.

## Fixes

- **Favorite color persistence**: Pawn Editor's favorite-color callback wrote the picked color into the shared `ColorDef.color` instead of changing which `ColorDef` `pawn.story.favoriteColor` references. Since `Pawn_StoryTracker` saves only the referenced def name, the edit vanished after reload/restart and altered other Pawns using that def for the rest of the session. The patch assigns the matching `ColorDef` to `pawn.story.favoriteColor` without editing the shared def, matching via the game's `IndistinguishableFrom` comparison (preferring `Misc`/`Ideo` when colors collide). Custom colors with no loaded `ColorDef` are rejected with a short message, keeping the previous color.
- **Pawn reference save/load**: Pawn Editor's inline-reference hook was attached only to `Scribe_References.Look<ILoadReferenceable>()`, while RimWorld calls closed instantiations such as `Look<Faction>()`, `Look<Pawn>()` and `Look<Ideo>()`. Under Harmony 3 on RimWorld 1.7 those calls bypassed the hook, so factions, ideologies, policies, relations and social thoughts were saved as bare LoadIDs and became null or random on load. This patch attaches Pawn Editor's existing logic to the open generic method, covering every `T : ILoadReferenceable`.
- **Ideo certainty on load**: nested `Pawn_IdeoTracker` instances resolve `"__FACTIONIDEO"` before the top-level Pawn, when Pawn Editor's `currentPawn` was null. Vanilla then assigned a random fallback ideo and randomized certainty. The patch falls back to the Pawn currently being loaded.
- **Thought deletion**: a Thought row's Delete button wasn't bound to that row's group. Clicking any row read the shared static `NeedsCardUtility.thoughtGroup` list, which only contained the final group after `GetRows()`. After loading it could also contain old `Thought_Memory` objects, producing `Tried to remove memory thought ... but it's not here`. Each row now deletes its own captured group.
- **Stale editor tables after loading**: `UITable` only invalidates when the target's `GetHashCode()` changes, but Pawn Editor overwrites the selected Pawn in place. The patch clears Pawn Editor's table caches after a file load, so Thoughts and other tab contents refresh without switching Pawns.

## Requirements and load order

- [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077) (`brrainz.harmony`)
- Core and DLCs
- [Pawn Editor](https://steamcommunity.com/sharedfiles/filedetails/?id=3219801790) (`ISOREX.PawnEditor`)
- **Pawn Editor Unofficial Fix**

## Installation

Extract the `PawnEditorUnofficialFix` folder from the archive into `RimWorld/Mods/`, enable it, and place it below Pawn Editor.

## Notes

- The mod has no settings or added content.
- Existing Pawn Editor 1.6 inline XML files remain compatible.
- Pawn files saved while the 1.7 reference bug was active contain only LoadIDs and lack the referenced object data. Those Pawns must be saved again after applying this patch.
- A favorite color edited with an older Pawn Editor or an earlier version of this patch was never written as a new color: the saved file still names the old color definition. After updating to 1.3.0, pick the wanted color once more and save the Pawn again.
- Log prefix: `[Pawn Editor Unofficial Fix]`. At startup the patch logs whether the FavoriteColor fix was installed.

## Build

Requires the .NET 10 SDK, RimWorld 1.7's `Assembly-CSharp.dll` and `UnityStubs.dll`, Harmony 3's `0Harmony.dll`, and Pawn Editor 1.7's `PawnEditor.dll`.
