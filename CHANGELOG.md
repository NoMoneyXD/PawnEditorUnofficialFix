# Changelog

## 1.3.0

- Fixed `favoriteColor` edits reverting after a save reload or game restart, the startup log now explicitly reports whether the FavoriteColor fix was installed.

## 1.2.0

- Added the Thought-row deletion fix: each Delete button now removes the Thought group belonging to the clicked row instead of the shared static final group.
- Added table cache invalidation after Pawn Editor finishes loading a file, so Thoughts and other tab contents refresh without switching Pawns.

## 1.1.0

- Fixed missing ideo / randomized certainty during load by providing the loading Pawn as fallback for `__FACTIONIDEO` and `__CURRENTPAWN`.

## 1.0.0

- Fixed reference save/load on RimWorld 1.7 / Harmony 3 by applying Pawn Editor's interceptor to every `Scribe_References.Look<T>()` instantiation.
