# cskript

cskript is basically skript (the minecraft plugin) but for CS2 / CounterStrikeSharp. you write `.cskript` files, drop them in the `scripts/` folder next to the plugin, and they just run. edit a file, save it, it reloads (or run `css_cskreload` if you're impatient).

it's an interpreter i wrote on top of CounterStrikeSharp, so (ALMOST) anything CSS can do, the goal is you can do it from a script. two full plugins already run on it (2 of my plugins from a while ago rewritten in this format)

this doc is everything you need to start writing stuff. if something's missing or weird, let  me know!.

---

## the basics

- one file = a bunch of **triggers** (things that run when X or whatever happens).
- **indentation matters a LOT** (like python / skript). use tabs or 4 spaces, just be consistent.
- a line ending in `:` opens a block, the indented lines under it are the body (just like  python)
- `#` starts a comment, again,  just like python
- strings go in `"double quotes"`. inside a string, `%stuff%` gets evaluated and dropped in.

smallest possible script:

```
command "hello":
    send chat " hey %sender's name%" to sender
```

that gives you `!hello` / `/hello` in chat and `css_hello` in console.

---

## variables

three kinds, the prefix tells cskript how long they live:

- `{_x}` - **local**. only exists while this one trigger runs. gone after.
- `{-x}` - **global & not saved**. shared across every trigger, wiped on map change / restart. use this for live state (who has godmode, cooldowns, etc).
- `{x}` - **global & saved**. same as above but written to `variables.json`, so it survives restarts. good for config/settings. (only saves simple stuff: numbers, text, bools etc)

lists work with `::` like skript:

```
set {-kills::%player's steamid%} to 0
add 1 to {-kills::%player's steamid%}
loop {-kills::*}:
    # loop-index = key, loop-value = value
    broadcast " %loop-index% has %loop-value% kills"
size of {-kills::*}        # how many
clear {-kills::*}          # clear the whole  list
delete {-kills::%id%}      # one entry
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
- everything else is named exactly what it's called, lowercased with spaces. so `DmgHealth` → `dmg health`, `Headshot` → `headshot`, `Site` → `site`, `X/Y/Z` → `x`/`y`/`z`, `Weapon` → `weapon`.

players come through as players (so `attacker's name` works), numbers as numbers, flags as true/false.

### common ones

`on player death`, `on player hurt`, `on player spawn`, `on player connect full`, `on player disconnect`, `on player jump`, `on round start`, `on round end`, `on round freeze end`, `on bomb planted`, `on bomb defused`, `on weapon fire`, `on item pickup`, `on grenade thrown`, `on player blind`, `on player team`.

short aliases exist: `on death`, `on hurt`, `on spawn`, `on connect`, `on disconnect`, `on jump`, `on blind`, `on freeze end`.

**the full list of all 272 is in `EVENTS.txt`.** if an event exists in cs2, you can hook it, even the obscure stuff.

### listeners (extra hooks that aren't "events")

same `on <name>:` syntax:

- `on map start` (gives you `map name`) / `on map end`
- `on client connected` / `on client disconnect` / `on client put in server` / `on client authorized` (give `player`, `slot`)
- `on chat` (gives `player`, `message`, `team chat`) - fires on every chat message
- `on buttons changed` (gives `player`, `pressed`, `released`)
- `on entity created` / `on entity spawned` / `on entity deleted` (give `entity`)
- `on hostname changed`, `on client voice`
- `on player take damage` / `on take damage` - **lets you change or block damage**, see the damage section below.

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

commands auto-register as `!name`, `/name` and `css_name`.

---

## timers

three types/flavors:

```
# run once later
after 3 seconds:
    broadcast " 3 seconds passed"

# repeating trigger
every 10 seconds:
    broadcast " still here"

# named timer you can cancel (every OR after)
command "spam":
    start timer "spam" every 2 seconds:
        broadcast " spam"

command "stop":
    cancel timer "spam"
```

`on next frame:` also exists for "do this one tick later" (useful after spawning/dropping stuff). units: `seconds`, `minutes`, `hours`.

---

## conditions (for `if`)

```
if player is valid:
if player is not alive:
if player is a bot:
if {-god::%player's steamid%} is set:
if player's health > 50:
if player's team is 3:                 # 2 = T, 3 = CT, 1 = spec (just like in css)
if player's name contains "admin":
if player is holding attack2:
if arg-string is "on":
if freeze period is false:
```

the words you can use after `is` / `is not`: `valid`, `set`, `null`, `true`, `false`, `dead`, `alive`, `connected`, `bot`, `empty`, `a number`. plus normal comparisons `> < >= <= = !=`, and you can chain with `and` / `or` / `not`. there's also a ternary: `set {_x} to 5 if player is alive else 0`.

---

## loops

```
loop all players:
    heal loop-player
loop all terrorists:          # or: counter-terrorists / spectators
    whatever
loop 8 times:
    # loop-number is 1..8
loop {-kills::*}:
    # loop-index, loop-value
```

---

## doing stuff (effects)

players:
```
set player's health to 100          # also: max health, armor, money, gravity, speed, team
set player's velocity to vector(0, 0, 500)
kill player                          # or: slay
respawn player
kick player
strip weapons from player
switch player to team 2
give named item "weapon_ak47" to player
drop player's active weapon
```

messages:
```
send chat " hi" to player
send center " big middle text" to player
send center html "<font color='red'>html text</font>" to player
send center alert " alert" to player
broadcast " message to everyone"
print " goes to server console"
```

colors in chat: drop `%red%`, `%green%`, `%white%`, `%grey%`, `%gold%`, etc. right into the string. full set: default, white, darkred, green, lightyellow, lightblue, olive, lime, red, lightpurple, purple, grey, yellow, gold, silver, blue, darkblue, bluegrey, magenta, lightred, orange.

world:
```
execute command "mp_restartgame 1"            # server command
execute client command "slot3" for player     # run a command as a player
teleport player's pawn to vector(0,0,100) with angles null and velocity null
```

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

`open menu ...` is the chat menu. want the fancy center screen whatever one? `open html menu "guns" for sender`.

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

## particles, sounds, beams, raytracing

```
spawn particle "particles/explosions_fx/explosion_c4_500.vpcf" at player's pawn's origin
spawn particle "..." at vector(0,0,64) for 3 seconds     # auto-removes after

play sound "sounds/ui/panorama/round_report_round_won_01.vsnd" to player
play sound "..." to all

set {_hit} to trace from player's pawn's origin to vector(0,0,0)
if {_hit}'s hit is true:
    send chat " hit something at %{_hit}'s point%" to player

draw beam from vector(0,0,64) to vector(500,0,64) width 3 color 255 0 0 for 5 seconds
```
---

## math + expressions you'll want

- numbers do the obvious: `+ - * / ^` and `mod`. `(parens)` work.
- functions: `floor() ceil() round() abs() sqrt() min() max() sin() cos() tan() pow() clamp(v,lo,hi) number(x)`.
- vectors: `vector(x,y,z)`, add/subtract them, `vec * scalar`, `distance between a and b`, `dot(a,b)`, `normalized vector(x,y,z)`, and `vec's x / y / z / length`.
- angles: `angle(pitch,yaw,roll)` and `ang's pitch / yaw / roll`.
- strings: `uppercase x`, `lowercase x`, `length of x`, `x contains y`, and `repeat "|" 10 times`.
- random: `random number between 1 and 10`, `random integer between 1 and 6`.
- handy values: `server time`, `tick interval`, `player count`, `map name`, `max players`, `freeze period`, `warmup period`, `game paused`, `pi`.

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

**heal every few seconds if you stand still-ish:** (just showing timers + loops)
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

## things to know

- changing a `command` / `every N seconds` / menu in a script needs a **server restart** to take effect. editing the *body* of events/commands hot-reloads fine, but brand-new triggers of those kinds don't register live.
- `{_local}` vars reset every trigger run - if you need something to stick between ticks or between events, use `{-global}`.
- `sender` can be null (server console) - guard player stuff with `if sender is valid`.
- errors dont* (better said shouldnt lol) crash the server. if a line breaks it logs `[CSkript] file:line -> error` and keeps going. check the server console if something's not firing.
- team numbers: 2 = T, 3 = CT, 1 = spectator.

that's the whole thing. go build something dumb fun or useful :D