<p align="center">
  <img src="docs/banner.png" alt="CSkript" width="760">
</p>

# cskript

cskript is basically skript (the minecraft plugin) but for CS2 / CounterStrikeSharp. you write `.cskript` files (or `.java`, `.kt`, `.lua`, `.py` - see [LANGUAGES.md](LANGUAGES.md)), drop them in the `scripts/` folder next to the plugin, and they just run. edit a file, save it, it reloads (or run `css_cskreload` / `!cskript` if you're impatient).

- **Docs:** https://marzzzdev.github.io/CSkript/
- **Releases:** https://github.com/MarzzzDev/CSkript/releases

it's an interpreter i wrote on top of CounterStrikeSharp, so (ALMOST) anything CSS can do, you can do it straight from a script. a few full plugins already run on it (including lifesteal and throwing knives rewritten in this format, plus an admin script).

this doc is everything you need to start writing stuff. if something's missing or weird, let me know!.

---

## install / building

grab the latest dll/zip from releases and drop `CSkript/` into `game/csgo/addons/counterstrikesharp/plugins/` so you end up with `plugins/CSkript/CSkript.dll` and `plugins/CSkript/scripts/*.cskript.disabled`.

included scripts ship with `.disabled` at the end by default so nothing runs unexpectedly on a fresh install. rename a file to strip `.disabled` (or toggle it in-game via `!cskript`) to enable it.

if you'd rather build it yourself (needs .NET 10 sdk, built against CounterStrikeSharp 1.0.381):

```bash
dotnet build -c Release
```

built-in commands:
- `css_cskreload` - reloads all `.cskript` files
- `!cskript` / `css_cskript` - opens the in-game control panel (needs `@css/root`), or prints loaded counts in server console
- `css_cskperf [on|off|reset]` - lightweight opt-in trigger performance profiler (zero overhead when off)

### VS Code Extension

install the bundled VS Code extension (`ide/cskript-vscode.vsix`) for full syntax highlighting, context-aware IntelliSense (all 272 events, listeners, properties, weapons, permissions, convars, maps, sounds, particles, and your file's functions/menus/variables/options), multi-word hover docs, Go-to-Definition, Document Outline, snippets, and live diagnostics:

**Windows (PowerShell):**
```powershell
irm https://github.com/MarzzzDev/CSkript/raw/main/ide/cskript-vscode.vsix -OutFile "$env:TEMP\cskript.vsix"; code --install-extension "$env:TEMP\cskript.vsix"; del "$env:TEMP\cskript.vsix"
```

**macOS / Linux:**
```bash
curl -L https://github.com/MarzzzDev/CSkript/raw/main/ide/cskript-vscode.vsix -o /tmp/cskript.vsix && code --install-extension /tmp/cskript.vsix && rm /tmp/cskript.vsix
```

Or download [`cskript-vscode.vsix`](https://github.com/MarzzzDev/CSkript/raw/main/ide/cskript-vscode.vsix) directly and install it in VS Code via **Extensions → `...` → Install from VSIX...**

---

## the basics

- one file = a bunch of **triggers** (things that run when X or whatever happens).
- **indentation matters a LOT** (like python / skript). use tabs or 4 spaces, just be consistent.
- a line ending in `:` opens a block, the indented lines under it are the body (just like python)
- `#` starts a comment, again, just like python
- strings go in `"double quotes"`. inside a string, `%stuff%` or `{var}` gets evaluated and dropped in.

smallest possible script:

```
command "hello":
    send chat " hey %sender's name%" to sender
```

that gives you `!hello` / `/hello` in chat and `css_hello` in console.

---

## variables

three kinds, the prefix tells cskript how long they live:

- `{_x}` - **local**. only exists while this one trigger/function runs. gone after.
- `{-x}` - **global & not saved**. shared across every trigger, wiped on restart. use this for live state (who has godmode, cooldowns, etc).
- `{x}` - **global & saved**. same as above but written to `variables.json`, so it survives restarts. good for config/settings. (only saves simple stuff: numbers, text, bools etc)

lists & math mutators:

```
set {-kills::%player's steamid%} to 0
add 1 to {-kills::%player's steamid%}
subtract 1 from {lives}
multiply {mult} by 2
divide {score} by 2

add "ak47" to {_guns::*}
remove "ak47" from {_guns::*}
sort {_guns::*}                # also: sort {_guns::*} descending
reverse {_guns::*}
shuffle {_guns::*}
split "a,b,c" by "," into {_parts::*}
set {_first} to first element of {_guns::*}   # also: last / random element of
loop {-kills::*}:
    # loop-index = key, loop-value = value
    broadcast " %loop-index% has %loop-value% kills"
size of {-kills::*}          # how many
join {_guns::*} with ", "    # turn into one string
clear {-kills::*}            # clear the whole list
delete {-kills::%id%}        # one entry
```

**options** are compile-time constants, set them at the top:

```
options:
    max_hp: 150
    tag: "[Server]"

command "heal":
    set sender's health to {@max_hp}
```

`{@name}` pulls an option. they don't change at runtime, that's what `{x}` globals are for.

---

## functions

if you don't wanna copy-paste the same block everywhere, define a function with `function "name":`, pass stuff with `with`, and optionally `return` a value:

```
function "bonus":
    set {_p} to arg 1
    set {_amt} to arg 2
    set {_p}'s health to {_p}'s health + {_amt}
    return {_p}'s health

command "boost":
    set {_hp} to call "bonus" with sender, 50
    send chat " %green%new hp: %{_hp}%" to sender
```

you can also just call one without capturing a return value: `call "give_kit" with player`.

---

## events

this is the big one. **every counter-strike sharp event is supported** & there's 272 of them. you write `on <event name>:` where the name is just the event in plain words.

```
on player death:
    broadcast " %attacker's name% killed %victim's name% with %weapon%"

on player spawn:
    set player's armor to 100

on round start:
    broadcast " round's live, good luck"

on bomb planted:
    broadcast " %player's name% planted at site %site%"
```

### how fields work

every event auto-fills variables with its data:

- the main player (the event's `userid`) is both `player` and `victim`.
- `attacker` is attacker (as you'd expect lol)
- everything else is named exactly what it's called, lowercased with spaces. so `DmgHealth` -> `dmg health`, `Headshot` -> `headshot`, `Site` -> `site`, `X/Y/Z` -> `x`/`y`/`z`, `Weapon` -> `weapon`.

players come through as players (so `attacker's name` works), numbers as numbers, flags as true/false.

### common ones

`on player death`, `on player hurt`, `on player spawn`, `on player connect full`, `on player disconnect`, `on player jump`, `on round start`, `on round end`, `on round freeze end`, `on bomb planted`, `on bomb defused`, `on weapon fire`, `on item pickup`, `on grenade thrown`, `on player blind`, `on player team`.

short aliases exist: `on death`, `on hurt`, `on damage`, `on spawn`, `on connect`, `on join`, `on disconnect`, `on leave`, `on quit`, `on jump`, `on blind`, `on freeze end`, `on player chat`, `on precache`, `on convar changed`, `on cvar changed`, `on load`.

**the full list of all 272 events + listeners is in [EVENTS.txt](EVENTS.txt).** if an event exists in cs2, you can hook it, even the obscure stuff.

### listeners (extra hooks that aren't "events")

same `on <name>:` syntax:

- `on map start` (`map name`) / `on map end`
- `on client connected` / `on client disconnect` / `on client disconnect post` / `on client put in server` / `on client voice` (`player`, `slot`)
- `on client authorized` (`player`, `slot`, `steamid`)
- `on hostname changed` (`hostname`)
- `on chat` (`player`, `message`, `team chat`) - fires on every chat message, `cancel chat` blocks it
- `on buttons changed` (`player`, `pressed`, `released`) / `on player use` (`player`, `target` - fires on `E` press)
- `on entity created` / `on entity spawned` / `on entity deleted` (`entity`)
- `on entity parent changed` (`entity`, `parent`)
- `on player take damage` / `on take damage` - **lets you change or block damage**, see the damage section below
- `on player take damage post` / `on take damage post` (`victim`, `attacker`, `damage`)
- `on server pre entity think` / `on server post entity think`
- `on server pre world update` (`simulating`) / `on server hibernation update` (`hibernating`)
- `on server precache resources` (use `precache "models/..."` inside it)
- `on server pre fatal shutdown` / `on update when not in game` (`frame time`)
- `on con var changed` (`convar`, `value`)
- `on game server steam api activated` / `on game server steam api deactivated` / `on metamod all plugins loaded`
- `on pre <event>:` - pre-hook any of the 272 game events; supports `cancel event` and `dont broadcast`
- `on command "<cmd>":` - intercept any built-in CS2 command (`jointeam`, `drop`, `kill`, etc.); supports `cancel command`
- `on entity output "<output>" of "<classname>":` - hook Source 2 entity I/O (`activator`, `caller`, `output`, `delay`, `cancel output`)
- `on custom event "<name>":` - cross-script events fired via `call event "<name>" [with <args>]`
- `on unload:` - cleanup hook that runs before reload or plugin unload
- `on start touch` (`entity 1`, `entity 2`)

---

## commands

```
command "give":
    if sender does not have permission "@css/generic":
        stop
    if arg-count < 2:
        send chat " usage: !give <weapon>" to sender
        stop
    give named item "weapon_%arg-string%" to sender
```

- `sender` = who ran it (can be null if it's the server console, so null-check with `is valid`).
- `arg-count` = number of args (the command itself counts as 1, so "no args given" is `arg-count < 2`).
- `arg-string` = everything after the command as one string.
- `arg 1`, `arg 2`, etc = individual args.
- permission check is just `if sender does not have permission "@flag": stop`.

commands auto-register as `!name`, `/name` and `css_name`. you can also attach aliases on the header: `command "xray" with aliases "wh", "esp":`.

---

## timers

```
# run once later
after 3 seconds:               # also supports dynamic durations: after {_delay} seconds:
    broadcast " 3 seconds passed"

# repeating trigger
every 10 seconds:
    broadcast " still here"

# every server tick
every tick:
    # runs 64 times a sec

# named timer you can cancel (every OR after)
command "spam":
    start timer "spam" every 2 seconds:
        broadcast " spam"

command "stop":
    cancel timer "spam"
```

you also have `on next frame:`, `on next world update:`, and `run on tick tick count + 64:` for scheduling stuff a tick or two later (super useful after spawning/dropping items). units: `ms`/`milliseconds`, `ticks`, `seconds`, `minutes`, `hours`.

---

## conditions (for `if`)

```
if player is valid:
if player is not alive:
if player is a bot:
if player is human:
if player is frozen / scoped / ducking / muted / gagged:
if player is on ground / in air / in buyzone:
if {-god::%player's steamid%} is set:
if player's health > 50:
if player's team is 3:                 # 2 = T, 3 = CT, 1 = spec (just like in css)
if player's name contains "admin":
if msg starts with "!":
if msg ends with "?":
if player is holding attack2:
if player has permission "@css/generic":
if player is in group "#css/admin":
if player can target victim:
if player has weapon "weapon_awp":
if arg-string is "on":
if freeze period is false:
```

words you can use after `is` / `is not`: `valid`, `set`, `null`, `true`, `false`, `dead`, `alive`, `connected`, `bot`, `human`, `frozen`, `scoped`, `ducking`, `muted`, `gagged`, `glowing`, `hidden`, `empty`, `a number`.

buttons for `is holding`: `attack`, `attack2`, `jump`, `duck`, `use`, `reload`, `speed`, `forward`, `back`, `left`, `right`, `score`, `inspect`.

normal comparisons `> < >= <= = !=` work, chain with `and` / `or` / `not` (or `&&` / `||`) with short-circuit evaluation, and there's a ternary: `set {_x} to 5 if player is alive else 0`.

instead of nesting a big tree of `if` statements, you can combine conditions, share a subject (`is valid and connected and alive`), and use `then` (block or one-liner):

```
# shared-subject chaining (evaluates the subject once & short-circuits)
if loop-player is valid and connected and alive then:
    heal loop-player by 5

if player is valid and in air and holding jump then
    send chat " mid-air!" to player

# compound conditions with optional then / colon
if attacker is set and valid and victim is set and attacker's team is not victim's team then:
    heal attacker by 10

# inline one-liners
if sender is not valid or dead then stop
else if sender's health < 50 then heal sender by 25
else send chat " full hp" to sender
```

expressions are compiled once into an AST and cached on load, and `and`/`or`/ternary all short-circuit, so multi-condition checks in `every tick:` stay fast without re-parsing strings every frame.

---

## loops

```
loop all players:
    heal loop-player
loop all alive players:          # also: dead players / bots / humans
loop all terrorists:             # also: counter-terrorists / spectators
loop all weapons of player:      # loop-weapon
loop all projectiles:            # loop-entity (grenades/mollies in flight)
loop all entities:               # loop-entity
loop all entities of "chicken":  # filtered by designer name
loop players within 300 of pos:  # also: alive players / entities within <r> of <pos> (binds loop-distance)
loop 8 times:                    # loop-number is 1..8
loop {-kills::*}:                # loop-index, loop-value
while {_i} < 10:
    add 1 to {_i}
    if {_i} = 5 then break       # break / exit loop exits only the enclosing loop; continue skips to next iteration
```

you can also register custom entity groups with `register <name> with handle ..., <field> ...` and loop over them (`loop all <names>:`) - check `scripts/knife.cskript` to see how thrown knives use it.

---

## doing stuff (effects)

players & admin stuff:
```
set player's health to 100
set player's velocity to vector(0, 0, 500)
heal player [by 25]
kill player                                 # or: slay
respawn player
kick player
ban player [for 10 minutes]
disconnect player
switch player to team 2                     # or: change team of player to 3
freeze player / unfreeze player
noclip player / unnoclip player
blind player [for 3 seconds] / unblind player
slap player [for 5 damage] [with force 400]
push player with vector(0, 0, 500)
swap player and other
bury player [by 35] / unbury player
mute player / unmute player
gag player / ungag player
silence player / unsilence player
set listen override of p1 to p2 as default|mute|hear
teleport entity to vector(0,0,100) with angles null and velocity null
deal [schema take] damage 50 from attacker to victim
```

weapons & money:
```
give [named item] "weapon_ak47" to player
give money 1000 to player
take money 500 from player
give armor 100 to player
strip weapons from player
remove weapon "weapon_awp" from player
drop player's active weapon
drop all weapons of player
equip "weapon_knife" for player
refill ammo of player
```

messages:
```
send chat " hi" to player
send center " big middle text" to player
send center html "<font color='red'>html text</font>" to player
send center alert " alert" to player
send console " console msg" to player
broadcast [chat|center|center html|center alert|console] " message to everyone"
print " goes to server console"
```

colors in chat: drop `%red%`, `%green%`, `%white%`, `%grey%`, `%gold%`, etc. right into the string. full set: default, white, darkred, green, lightyellow, lightblue, olive, lime, red, lightpurple, purple, grey, yellow, gold, silver, blue, darkblue, bluegrey, magenta, lightred, orange.

world, convars, perms & match control:
```
color entity to 255 80 80 [200]
hide entity / show entity
hide player from enemies|all|teammates|<viewer>   # CheckTransmit per-player invisibility (hides pawn + weapons)
show player to enemies|all|teammates|<viewer>
clear visibility of player / clear all visibility
glow player color 0 255 0 [range 5000] [for all|enemies|teammates|<viewer>]
unglow player / unglow all
show glow of target to all|enemies|teammates|<viewer>
hide glow of target from all|enemies|teammates|<viewer>
set glow viewer player to true|false
scale entity to 1.5
set model of entity to "models/..."
parent entity to target / unparent entity
remove entity
fire input "Open" [with ""] on entity
explode at pos [damage 100] [radius 300] [knockback 500] [from attacker]
shake player [amplitude 12] [for 2 seconds]
fade player color 255 0 0 [180] [for 1 seconds]
precache "models/..."

grant permission "@css/vip" to player
revoke permission "@css/vip" from player
add player to group "#css/vip"
remove player from group "#css/vip"
set immunity of player to 50

set convar "sv_gravity" to 400
set fake convar "sv_cheats" to "1" for player
execute command "mp_restartgame 1"
execute client command "slot3" for player
execute client command from server "status" for player

terminate round [in 3 seconds] [with reason 10]
set t score to 10 / set ct score to 10
defuse bomb
pause match / unpause match
change map to "de_mirage"
save variables / reload scripts
```

---

## properties

read with `player's <prop>`, write with `set player's <prop> to <val>` (chaining like `set player's active weapon's clip to 99` works too).

- **player read:** `slot`, `name`, `userid`, `steamid`, `steamid2`, `steamid3`, `ip`, `team`, `clan`, `ping`, `score`, `mvps`, `fov`, `kills`, `deaths`, `assists`, `damage dealt`, `money`, `voice flags`, `muted`, `gagged`, `buttons`, `alive`, `pawn`, `controller`, `active weapon`, `weapon count`, `health`, `max health`, `armor`, `has helmet`, `has defuser`, `gravity`, `speed`, `move type`, `scoped`, `in buyzone`, `on ground`, `in air`, `ducking`, `frozen`, `flash duration`, `flash alpha`, `origin`, `velocity`, `view offset`, `eye position`, `eye angles`, `rotation`, `model`, `scale`, `aim position`, `aim entity`, `aim target`
- **player write:** `health`, `max health`, `armor`, `has helmet`, `has defuser`, `gravity`, `speed`, `velocity`, `money`, `team`, `fov`, `clan`, `name`, `score`, `mvps`, `kills`, `deaths`, `assists`, `flash duration`, `flash alpha`, `frozen`, `noclip`, `godmode`, `invisible`, `alpha`, `model`, `scale`, `origin`, `angles`, `move type`, `voice flags`, `muted`, `no block`, `solid`
- **entity read:** `designer name`, `classname`, `handle`, `index`, `health`, `max health`, `team`, `gravity`, `move type`, `flags`, `origin`, `velocity`, `rotation`, `scale`, `owner`

---

## weapon stats & raw schema

you can read and edit weapon VData stats straight off a weapon entity:

```
command "supergun":
    set {_w} to sender's active weapon
    if {_w} is valid:
        set {_w}'s weapon damage to 80
        set {_w}'s max clip to 100
        set {_w}'s clip to 100
        set {_w}'s cycle time to 0.05
        set {_w}'s is full auto to true
```

weapon props (read & write): `clip`, `reserve`, `next attack` (`next primary attack`), `next secondary attack`, `max clip`, `max reserve`, `weapon damage`, `weapon range`, `weapon speed`, `cycle time`, `armor ratio`, `penetration`, `headshot multiplier`, `spread`, `bullets`, `is full auto`, `weapon price`, `kill award` (plus read-only `designer name`, `handle`, `index`, `clip2`, `owner`).

if something isn't wrapped as a property yet, you can read/write raw Source 2 schema fields directly:

```
set schema int of player's pawn class "CBaseEntity" field "m_iHealth" to 200
set {_hp} to schema int of player's pawn class "CBaseEntity" field "m_iHealth"
```

supports `int`, `float`, `bool`, and `string`.

---

## menus

define a menu once, open it whenever. the option bodies run as the player who clicked (that player is `player` / `sender`):

```
menu "guns":
    title: "Buy a gun"
    option "AK-47":
        give named item "weapon_ak47" to player
    option "AWP":
        give named item "weapon_awp" to player

command "buy":
    open menu "guns" for sender
```

`open menu ...` is the chat menu. want the fancy center screen whatever one? `open html menu "guns" for sender`. there's also `open console menu "guns" for sender` and `close menu for sender`. titles and option labels expand `%expr%` / `{var}` when opened.

you can also build menus dynamically at runtime:

```
create menu "players" titled "Pick a player"
loop all alive players:
    add option "%loop-player's name%" to menu "players" running "slap_target" with loop-player
open html menu "players" for sender
```

---

## damage modification

hook `on player take damage`, then either change the number or cancel it:

```
# godmode toggle
command "god":
    if {-god::%sender's steamid%} is set:
        delete {-god::%sender's steamid%}
    else:
        set {-god::%sender's steamid%} to true

on player take damage:
    if {-god::%victim's steamid%} is set:
        cancel damage

# or half damage for everyone
on player take damage:
    set damage to damage / 2
```

you get `victim`, `attacker`, and `damage`. `set damage to X` changes it, `cancel damage` blocks it completely.

---

## particles, sounds, beams, lights, raytracing

all `spawn ...` commands bind `last spawned` so you can mess with the entity right after spawning it.

```
spawn particle "particles/explosions_fx/explosion_c4_500.vpcf" at player's pawn's origin
spawn particle "particles/burning_fx/burning_character.vpcf" on player for 5 seconds
spawn light at player's eye position color 255 200 100 brightness 3 radius 250 for 5 seconds
spawn prop "models/props/..." at pos for 10 seconds
spawn entity "chicken" at pos for 20 seconds

play sound "sounds/ui/panorama/round_report_round_won_01.vsnd" to player
play sound "..." volume 0.3 to all
play sound "..." volume 0.5 at pos
play sound "SoundEventName" volume 0.8 on entity   # 3D world sound on an entity

set {_hit} to trace from player's eye position to vector(0,0,0) [ignoring player]
if {_hit}'s hit is true:
    send chat " hit something at %{_hit}'s point%" to player

draw beam from vector(0,0,64) to vector(500,0,64) width 3 color 255 0 0 for 5 seconds
draw text "hello" at vector(0,0,100) size 42 color 255 255 255 for 5 seconds
```

---

## math + expressions you'll want

- numbers do the obvious: `+ - * / ^` and `mod`. `(parens)` work.
- math funcs: `floor() ceil() round() abs() sqrt() min() max() sin() cos() tan() asin() acos() atan2() log() exp() sign() deg() rad() pow() clamp(v,lo,hi) lerp(a,b,t) number(x)`.
- vectors: `vector(x,y,z)`, add/subtract them, `vec * scalar`, `distance between a and b`, `dot(a,b)`, `cross(a,b)`, `normalized vector(x,y,z)`, `reflect v across normal`, `slide v along normal`, `random vector`, `forward/right/up vector of <player|ang>`, `eye position of <player>`, and `vec's x / y / z / length`.
- angles: `angle(pitch,yaw,roll)`, `angle from a to b`, and `ang's pitch / yaw / roll`.
- strings: `uppercase x`, `lowercase x`, `trim x`, `length of x`, `x contains y`, `replace "a" with "b" in x`, `substring of x from 0 to 5`, `index of "a" in x`, `join {list::*} with ", "`, `repeat "|" 10 times`.
- random: `random number between 1 and 10`, `random integer between 1 and 6`.
- player lookups: `player named "marz"`, `player with userid 2`, `player with slot 0`, `player with steamid "..."`, `random [alive] player`, `random [alive] terrorist`, `random [alive] ct`, `nearest player to <player|vec>`.
- handy values: `server time`, `unix time`, `tick interval`, `tick count`, `engine time`, `frame time`, `player count`, `alive count`, `t count`, `ct count`, `t score`, `ct score`, `round number`, `bomb planted`, `bomb time left`, `bomb position`, `map name`, `max players`, `freeze period`, `warmup period`, `game paused`, `entity count`, `entity count of "chicken"`, `convar "sv_gravity"`, `client convar "cl_interp" of player`, `immunity of player`, `pi`.

---

## a couple full examples

**low-grav command:**
```
command "moon":
    if sender is valid:
        set sender's gravity to 0.25
        send chat " %green%moon mode" to sender
```

**killstreak rewards:**
```
on player death:
    if attacker is valid:
        if attacker's team is not victim's team:
            add 1 to {-streak::%attacker's steamid%}
            set {_s} to {-streak::%attacker's steamid%}
            if {_s} = 3:
                give named item "weapon_hegrenade" to attacker
                send chat " %gold%3 kill streak! have a nade" to attacker
            if {_s} >= 5:
                set attacker's health to 200
                send chat " %gold%rampage! +hp" to attacker

on player spawn:
    delete {-streak::%player's steamid%}
```

**heal every few seconds:** (showing timers + loops)
```
every 3 seconds:
    loop all players:
        if loop-player is alive:
            set {_pawn} to loop-player's pawn
            if {_pawn} is set:
                if {_pawn}'s health < 100:
                    set loop-player's health to {_pawn}'s health + 5
```

---

## included scripts

all bundled scripts in `scripts/` end in `.cskript.disabled` by default (remove `.disabled` to enable, or toggle in-game with `!cskript`):
- [scripts/ricochet.cskript.disabled](scripts/ricochet.cskript.disabled) - Ricochet arena (`!ricochet`, `!skill`, `!rc`) with homing accelerating orb, wall reflections, anti-spam timing parries (0.24s swing window + instant reset on hit), and 4 movement skills (`Dash`, `Super Jump`, `Phase Blink`, `Time Slow`)
- [scripts/rpg.cskript.disabled](scripts/rpg.cskript.disabled) - custom RPG-7 rocket launcher (`!rpg`) showcasing weapon VData, model/tint, precache, particles, SFX, gravity arc, and TF2-style rocket jumping
- [scripts/lifesteal.cskript.disabled](scripts/lifesteal.cskript.disabled) - full lifesteal gamemode (health drain, max hp, multiplier, round carry-over, hud)
- [scripts/knife.cskript.disabled](scripts/knife.cskript.disabled) - charge-up spinning throwing knives with ray/capsule hit detection and fake killfeed icons
- [scripts/admin.cskript.disabled](scripts/admin.cskript.disabled) - admin commands & menu (`!admin`, `!freeze`, `!noclip`, `!slap`, `!bury`, `!blind`, `!mute`, `!gag`, `!scale`, `!invis`, `!cvar`)

---

## things to know

- adding a brand-new `command` / `every N seconds` / event / listener now **hot-registers on reload** (no server restart needed!).
- `options:` are scoped **per script file**, so two scripts with the same option name won't overwrite each other.
- built-in cooldowns: `set cooldown "dash" of player to 3 seconds`, `if cooldown "dash" of player is active then stop` (or `is ready`, or read remaining seconds with `%cooldown "dash" of player%`), `delete cooldown "dash" of player`.
- custom killfeed icons: `set killfeed icon of player to "knife"`.
- `{_local}` vars reset every trigger run - if you need something to stick between ticks or between events, use `{-global}`.
- `sender` can be null (server console) - guard player stuff with `if sender is valid`.
- `while` loops stop at 10k iterations and recursive functions cap at depth 32 so you don't freeze the server by accident.
- errors dont* (better said shouldnt lol) crash the server. if a line breaks it logs `[CSkript] file:line -> error` and keeps going. check the server console if something's not firing.
- team numbers: 2 = T, 3 = CT, 1 = spectator.

that's the whole thing. go build something dumb fun or useful :D
