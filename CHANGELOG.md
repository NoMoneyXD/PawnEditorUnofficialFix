# Changelog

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
