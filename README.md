# Pawn Editor Unofficial Fix

Made by DeepSeek-V4.1-Flash-1214.

An unofficial Harmony bug-fix patch for [Pawn Editor](https://steamcommunity.com/sharedfiles/filedetails/?id=3219801790) on RimWorld 1.7.

> It does not modify Pawn Editor, and it is not affiliated with or endorsed by the Pawn Editor authors.

[中文](README.zh-hans.md)

## About

This mod fixed various bugs of Pawn Editor. Now you can keep saved pawn attributes and favorite color, edit pawn thoughts, see the right age when switching pawns on the Animal/Mech tab, keeps No Faction on the Humanlike category page, prevents invalid Ideology role assignments that vanilla rejects, and auto refresh the editor after loading a pawn.

But notice that the favorite color should be one of the preset colors. If you choose a color match none of presets, this mod will remind you that you can't save.

## Fixes

- **Pawn reference save/load**: Pawn Editor's inline-reference hook was attached only to `Scribe_References.Look<ILoadReferenceable>()`, while RimWorld calls closed instantiations such as `Look<Faction>()`, `Look<Pawn>()` and `Look<Ideo>()`. Under Harmony 3 on RimWorld 1.7 those calls bypassed the hook, so factions, ideologies, policies, relations and social thoughts were saved as bare LoadIDs and became null or random on load. This patch attaches Pawn Editor's existing logic to the open generic method, covering every `T : ILoadReferenceable`.
- **Ideo certainty on load**: nested `Pawn_IdeoTracker` instances resolve `"__FACTIONIDEO"` before the top-level pawn, when pawn Editor's `currentPawn` was null. Vanilla then assigned a random fallback ideo and randomized certainty. The patch falls back to the pawn currently being loaded.
- **Thought deletion**: a Thought row's Delete button wasn't bound to that row's group. Clicking any row read the shared static `NeedsCardUtility.thoughtGroup` list, which only contained the final group after `GetRows()`. After loading it could also contain old `Thought_Memory` objects, producing `Tried to remove memory thought ... but it's not here`. Each row now deletes its own captured group.
- **Stale editor tables after loading**: `UITable` only invalidates when the target's `GetHashCode()` changes, but pawn Editor overwrites the selected pawn in place. The patch clears Pawn Editor's table caches after a file load, so Thoughts and other tab contents refresh without switching pawns.
- **Animal/Mech Age display**: the Animal and Mech Bio tab keeps the text shown in its Age field in a numeric input buffer on the tab worker. That worker is reused for the whole session. On switching pawns the value is re-read from the new pawn, but `Widgets.TextFieldNumeric` keeps displaying the non-null buffer holding the previous pawn's age; only the </> buttons and `SetAge` clear it. The patch clears the Animal/Mech buffer when the tab is drawn for a different pawn (without discarding partial input while editing the same pawn), and also resets it after a file load.
- **Animal/Mech non-negative age**: negative ages are set back to 0 with a notification, avoiding the later `Tried to calculate period for negative ticks` error.
- **No Faction category**: Pawn Editor only finds factionless pawns through `PawnEditor_PawnsFinder.GetHumanPawnsWithoutFaction()` and never filters that list by category, but `CheckChangeTabGroup` still chooses the Animal/Mech tab group from `selectedCategory`. Selecting Animals or Mechs after choosing No Faction therefore showed a no-faction Human through the Animal/Mech Bio page (age, gender, training, bonding) and used the Animal/Mech save folder. The patch keeps No Faction on the Humans category, disables the Animals and Mechs entries in the left category dropdown while No Faction is active, and leaves the faction overview when No Faction is chosen.
- **Ideology role faction change**: If a factionless pawn already holds an Ideology role (for example from a file saved while the bug was active), changing that pawn's faction calls `Precept_RoleSingle.Notify_MemberChangedFaction`, whose vanilla code evaluates `oldFaction.IsPlayer`; with no old faction this throws `NullReferenceException` inside `Pawn.SetFaction`. Pawn Editor's faction-change handler aborts before it stores the new `selectedFaction` and refreshes, so the pawn changes faction while the page stays on No Faction until the player selects the faction again. The patch skips that notification when the old faction is null (the base notification is empty and the unassign branch only applies to the player faction), letting `SetFaction` finish and the editor switch to the new faction.
- **Invalid Ideology role assignment**: Pawn Editor lists every role in `Ideo.cachedPossibleRoles` without checking `Precept_Role.ValidatePawn`. Choosing a role for a pawn that vanilla rejects therefore calls `Precept_RoleSingle.Assign`, logs `Invalid pawn assigned to ... role`, and still assigns it; the same validation then removes the role again during `RecacheActivity` or loading. The patch wraps Pawn Editor's role menu actions and reuses vanilla `Precept_Role.ValidatePawn`: when it rejects the pawn, clicking a role shows a reason and skips the assignment. This covers No Faction, dead or destroyed pawns, player-faction pawns that are not free non-slave colonists, and pawns that do not meet the role's requirements. The role menu and the `None` option remain available, and valid pawns are unaffected.
- **Favorite color persistence**: Pawn Editor's favorite-color callback wrote the picked color into the shared `ColorDef.color` instead of changing which `ColorDef` `pawn.story.favoriteColor` references. Since `Pawn_StoryTracker` saves only the referenced def name, the edit vanished after reload/restart and altered other pawns using that def for the rest of the session. The patch assigns the matching `ColorDef` to `pawn.story.favoriteColor` without editing the shared def, matching via the game's `IndistinguishableFrom` comparison (preferring `Misc`/`Ideo` when colors collide). Custom colors with no loaded `ColorDef` are rejected with a short message, keeping the previous color.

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
- Log prefix: `[Pawn Editor Unofficial Fix]`. At startup the patch logs whether each optional fix (FavoriteColor, Animal/Mech Age, No Faction category, Ideology role faction change, Ideology role assignment guard) was installed.

## Build

Requires the .NET 10 SDK, RimWorld 1.7's `Assembly-CSharp.dll` and `UnityStubs.dll`, Harmony 3's `0Harmony.dll`, and Pawn Editor 1.7's `PawnEditor.dll`.
