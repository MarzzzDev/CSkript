## what's new in v2.1.0

- per-player entity & player visibility backed by `CheckTransmit` (lazy-hooked, zero overhead when unused): `hide <target> from <viewer|all|enemies|teammates>`, `show <target> to ...`, `clear visibility of <target>`, `clear all visibility`
- native server-side player glow outlines with per-viewer `CheckTransmit` filtering: `glow <player> color <r> <g> <b> [range <n>] [for <viewer|all|enemies|teammates>]`, `unglow <player|all>`, `show/hide glow of <target> to/from ...`, `set glow viewer <player> to <bool>`, plus `is glowing` / `is hidden` checks
- `break` / `exit loop` for breaking out of only the enclosing `loop` or `while` without stopping the whole trigger
- `on unload:` cleanup trigger, `on pre <event>:` with `cancel event` and `dont broadcast`, `on command "<cmd>":` with `cancel command`, `on entity output "<out>" of "<cls>":` with `cancel output`, and `on custom event "<name>":` with `call event "<name>" [with <args>]`
- command aliases: `command "name" with aliases "a", "b":`
- dynamic menus: `%expr%`/`{var}` expansion in menu titles and options, plus `create menu`, `add option ... running "<func>" [with <args>]`, `clear menu`
- dynamic durations in `after {_sec} seconds:` and `start timer ...`
- list & string helpers: `split <str> by <sep> into {list::*}`, `reverse {list::*}`, `sort {list::*} descending`, `first`/`last`/`random element of {list::*}`, fixed multi-char `repeat`
- raytrace ignore filter: `trace from <a> to <b> ignoring <entity>`
- opt-in trigger profiler: `css_cskperf [on|off|reset]`
- fixed `drop all weapons of <player>`
- options now expand `%color%` / `{var}` tags automatically when resolved

## install

extract `CSkript-v2.1.0.zip` into `game/csgo/addons/counterstrikesharp/plugins/` so you have `plugins/CSkript/CSkript.dll` and `plugins/CSkript/scripts/*.cskript.disabled`. rename any script to remove `.disabled` (or toggle it in-game via `!cskript`) to enable it.

built against CounterStrikeSharp `1.0.381` (.NET 10). see `README.md` for full syntax & examples.
