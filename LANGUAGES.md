# other languages

you don't have to write `.cskript` if you already know java, kotlin, lua, or python. drop a `.java`, `.kt`, `.lua`, or `.py` file straight into `scripts/` and cskript compiles it into normal triggers on load/reload. hot reload and `!cskript` enable/disable work the same way.

if something looks weird when a script runs, use `css_cskdump <filename>` in console to see what it compiled down to.

if you ever need a specific cskript line that doesn't have a wrapper yet, you can drop raw cskript anywhere with `CSkript.run("...")` (java/kotlin) or `cskript("...")` (lua/python).

---

## java (`.java`)

styled like spigot / paper minecraft plugins. `package` and `import` lines are ignored so your IDE stays happy.

```java
public class KillRewards extends CS2Plugin {

    @EventHandler
    public void onKill(PlayerDeathEvent e) {
        Player killer = e.getAttacker();
        Player victim = e.getVictim();
        if (killer == null || killer == victim) {
            return;
        }
        killer.setHealth(Math.min(killer.getHealth() + 20, 100));
        killer.sendMessage(" %green%+20 HP%white% for killing " + victim.getName());
    }

    @Command(name = "heal", aliases = {"h"})
    public void onHeal(Player sender, String[] args) {
        if (!sender.hasPermission("@css/generic")) {
            sender.sendMessage(" %red%no perms");
            return;
        }
        sender.heal();
    }

    @Schedule(every = "30s")
    public void tickMsg() {
        for (Player p : Server.getAlivePlayers()) {
            p.sendCenter("HP: " + p.getHealth());
        }
    }
}
```

annotations:
- `@EventHandler` (reads the event from the parameter type like `PlayerDeathEvent`, `PlayerHurtEvent`, `PlayerSpawnEvent`, `RoundStartEvent`, `WeaponFireEvent`, or pass `@EventHandler("player_death")` / `@EventHandler(event = "player_hurt", pre = true)`)
- `@Command("name")` or `@Command(name = "heal", aliases = {"h", "hp"})`
- `@Schedule(every = "10s")` / `@Every("10s")` / `@Tick` / `@OnLoad` / `@OnUnload`
- any method without an annotation becomes a callable cskript `function`

player methods: `sendMessage`, `sendCenter`, `sendAlert`, `heal`, `kill`, `respawn`, `freeze`, `unfreeze`, `noclip`, `unnoclip`, `mute`, `unmute`, `stripWeapons`, `refillAmmo`, `setHealth`, `setArmor`, `setSpeed`, `setGravity`, `setMoney`, `setGod`, `giveWeapon`, `teleport`, `playSound`, `slap(dmg, force)`, `blind(sec)`, `setColor(r, g, b, a)`, `kick`, `openMenu`.

getters: `getName()`, `getHealth()`, `getArmor()`, `getSteamId()`, `getTeam()`, `getMoney()`, `getPosition()`, `isAlive()`, `isValid()`, `hasPermission("...")`.

server helpers: `Server.broadcast(...)`, `Server.setConvar("name", val)`, `Server.execute("cmd")`, `Server.terminateRound(2)`, `Server.getPlayer(name)`, `Server.getPlayers()`, `Server.getAlivePlayers()`, `Server.after("2s", () -> { ... })`, `Store.set/get/delete` (saved), `Session.set/get/delete` (session).

---

## kotlin (`.kt`)

top-level DSL blocks, string templates (`"$name"` and `"${victim.name}"`), `val`/`var`.

```kotlin
onLoad {
    broadcast(" %green%[KT]%white% loaded")
}

on<PlayerDeathEvent> {
    if (attacker == null || attacker == victim) return
    attacker.heal()
    attacker.sendMessage(" %green%nice kill on ${victim.name}")
}

command("godmode", aliases = listOf("gm")) {
    if (!sender.hasPermission("@css/generic")) return
    if (session["god_${sender.steamId}"] != null) {
        session.remove("god_${sender.steamId}")
        sender.setGod(false)
        sender.sendMessage(" %red%god off")
    } else {
        session["god_${sender.steamId}"] = true
        sender.setGod(true)
        sender.sendMessage(" %green%god on")
    }
}

every("20s") {
    for (p in alivePlayers) {
        p.sendCenter("hp: ${p.health}")
    }
}
```

triggers: `on<PlayerDeathEvent> { }`, `on("player_death") { }`, `onPre("...") { }`, `command("name", aliases = listOf(...)) { }`, `every("10s") { }`, `onTick { }`, `onLoad { }`, `onUnload { }`, `fun helper() { }`.

---

## lua (`.lua`)

styled like gmod / fivem (`hook.Add`, `concommand.Add`, `timer.Every`, `timer.Simple`, colon methods, `..` concat).

```lua
hook.Add("PlayerDeath", "kill_refill", function(e)
    local killer = e.attacker
    local victim = e.victim
    if not killer or killer == victim then return end
    killer:SetHealth(100)
    killer:ChatPrint(" %green%full hp%white% for killing " .. victim:Name())
end)

concommand.Add("slap", function(sender, args)
    if not sender:HasPermission("@css/generic") then return end
    local target = player.Find(args[1])
    if not target then
        sender:ChatPrint(" %red%player not found")
        return
    end
    target:Slap(5, 450)
end)

timer.Every("25s", function()
    for _, p in ipairs(player.GetAlive()) do
        p:CenterPrint("alive hp: " .. p:Health())
    end
end)
```

note: `args[1]` is the first command argument in lua (1-indexed like normal lua).

---

## python (`.py`)

decorators, indentation blocks, f-strings, and direct property assignment (`killer.health = 100`).

```python
@on_load
def init():
    broadcast(" %green%[PY]%white% ready")

@event("player_death")
def on_kill(e):
    killer = e.attacker
    victim = e.victim
    if not killer or killer == victim:
        return
    killer.health = 100
    killer.send_chat(f" %green%full hp%white% for killing {victim.name}")

@command("lowgrav", aliases=["lg"])
def low_grav(sender, args):
    if not sender.has_permission("@css/generic"):
        sender.send_chat(" %red%no perms")
        return
    set_convar("sv_gravity", 250)
    broadcast(" %lightblue%low gravity on")

@every("15s")
def hud_loop():
    for p in alive_players():
        p.send_center(f"HP: {p.health}")
```

decorators: `@event("...")`, `@pre_event("...")`, `@command("name", aliases=[...])`, `@every("15s")`, `@on_tick`, `@on_load`, `@on_unload`.

properties you can assign directly: `p.health`, `p.armor`, `p.speed`, `p.gravity`, `p.money`.
