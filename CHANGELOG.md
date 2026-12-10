## what's new in v2.0.11

- hot-registering on reload: adding new `command`, `every N seconds`, `on <event>`, `on start touch`, or listeners now hooks live on reload without restarting the server
- fixed `FileSystemWatcher` getting garbage collected so saving/renaming scripts reliably auto-reloads
- fixed script commands crashing CS2 if their name collided with a built-in Source 2 convar (e.g. `skill`) by auto-prefixing `css_`
- per-file `options:` scoping so two scripts with the same option names don't overwrite each other
- built-in cooldown helpers: `set cooldown "name" [of player] to <duration>`, `delete cooldown ...`, and `cooldown "name" [of player] is active / is ready` (also returns remaining seconds)
- 3D entity audio: `play sound "<SoundEvent>" [volume <v>] on <entity>`
- minigame helpers: `on player use` (`player`, `target`), `loop [all] [alive] players|entities within <radius> of <pos>` (binds `loop-distance`), and `set killfeed icon of <player> to "<weapon>"`
- added `scripts/ricochet.cskript.disabled` (`!ricochet`, `!skill`, `!rc`) as a new example minigame

## install

extract `CSkript-v2.0.11.zip` into `game/csgo/addons/counterstrikesharp/plugins/` so you have `plugins/CSkript/CSkript.dll` and `plugins/CSkript/scripts/*.cskript.disabled`. rename any script to remove `.disabled` (or toggle it in-game via `!cskript`) to enable it.

built against CounterStrikeSharp `1.0.381` (.NET 10). see `README.md` for full syntax & examples.
