## what's new in v2.0.1

- bundled scripts now end in `.cskript.disabled` by default so nothing runs unexpectedly on a fresh install (strip `.disabled` or use `!cskript` -> **Enable / Disable scripts** to toggle them; file watcher auto-reloads on rename)
- flattened `if` treeing: chain conditions with `and` / `or` (or `&&` / `||`), share a subject (`if loop-player is valid and connected and alive then:`), and write one-liners (`if sender is not valid or dead then stop`, `else if ... then ...`, `else ...`)
- added `does [not] exist[s]` condition support
- performance overhaul: expressions & string templates are now compiled once into cached AST nodes on load (no re-lexing every tick), `and`/`or`/ternary short-circuit properly, `If`/`ElseIf`/`Else` chains are folded at parse time, and `cs_gamerules`, event reflection, and tick contexts are cached/reused
- fixed `play sound "sounds/..."` using CS2's `play` command instead of CS:GO's removed `playvol`, and fixed `spawn particle ... on <entity>` applying player chest Z-offset to non-player props
- added `scripts/rpg.cskript.disabled` (`!rpg`) showcasing custom weapon VData, model/tint, precache, particles, close/distant SFX, missile gravity arc, and TF2-style rocket jumping
- cleaned up `lifesteal`, `knife`, and `admin` scripts to use the new flattened `if ... and ... then` syntax

## install

extract `CSkript-v2.0.1.zip` into `game/csgo/addons/counterstrikesharp/plugins/` so you have `plugins/CSkript/CSkript.dll` and `plugins/CSkript/scripts/*.cskript.disabled`. rename any script to remove `.disabled` (or toggle it in-game via `!cskript`) to enable it.

built against CounterStrikeSharp `1.0.381` (.NET 10). see `README.md` for full syntax & examples.
