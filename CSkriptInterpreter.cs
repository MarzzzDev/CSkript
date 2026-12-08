using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Menu;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API.Modules.Utils;
using System.Drawing;
using VectorCS = CounterStrikeSharp.API.Modules.Utils.Vector;

namespace CSkript;

public partial class CSkript
{
    private void runTrigger(Trigger trigger, ScriptContext ctx)
    {
        try
        {
            runBlock(trigger.Body, ctx);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[{ModuleName}] {trigger.Source}:{trigger.Line}: runtime error: {e.Message}");
        }
    }

    private void runBlock(List<Stmt> stmts, ScriptContext ctx)
    {
        for (int i = 0; i < stmts.Count; i++)
        {
            // flow  broken by stop/continue
            if (ctx.Flow != Flow.Normal)
                return;

            var s = stmts[i];

            switch (s.Kind)
            {
                case StmtKind.If:
                {
                    bool hit = false;
                    if (evalBool(s.Text, ctx))
                    {
                        runBlock(s.Children, ctx);
                        hit = true;
                    }

                    int j = i + 1;
                    while (j < stmts.Count && (stmts[j].Kind == StmtKind.ElseIf || stmts[j].Kind == StmtKind.Else))
                    {
                        var branch = stmts[j];
                        if (!hit && ctx.Flow == Flow.Normal)
                        {
                            if (branch.Kind == StmtKind.ElseIf && evalBool(branch.Text, ctx))
                            {
                                runBlock(branch.Children, ctx);
                                hit = true;
                            }
                            else if (branch.Kind == StmtKind.Else)
                            {
                                runBlock(branch.Children, ctx);
                                hit = true;
                            }
                        }
                        j++;
                    }
                    i = j - 1;
                    break;
                }

                // these only run as part of the if above so we skip if we land on one alone
                case StmtKind.ElseIf:
                case StmtKind.Else:
                    break;

                case StmtKind.Loop:
                    runLoop(s, ctx);
                    break;

                case StmtKind.NextFrame:
                {
                    var snap = snapshotContext(ctx);
                    var body = s.Children;
                    Server.NextFrame(() =>
                    {
                        try { runBlock(body, snap); }
                        catch (Exception e) { Console.WriteLine($"[{ModuleName}] next frame error: {e.Message}"); }
                    });
                    break;
                }

                case StmtKind.After:
                {
                    var snap = snapshotContext(ctx);
                    var body = s.Children;
                    double delay = double.TryParse(s.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d) ? d : 0;
                    AddTimer((float)delay, () =>
                    {
                        try { runBlock(body, snap); }
                        catch (Exception e) { Console.WriteLine($"[{ModuleName}] delayed block error: {e.Message}"); }
                    });
                    break;
                }

                case StmtKind.Timer:
                    startNamedTimer(s, ctx);
                    break;

                default:
                    runLeaf(s, ctx);
                    break;
            }
        }
    }

    private void runLoop(Stmt stmt, ScriptContext ctx)
    {
        string spec = stmt.Text.Trim();
        string low = spec.ToLower();

        // "N times"
        if (low.EndsWith(" times") || low == "times")
        {
            string nExpr = spec.Substring(0, spec.Length - 5).Trim(); // drop times
            int n = (int)Math.Round(evalNum(nExpr, ctx));
            object? prev = ctx.Binds.GetValueOrDefault("loop-number");
            for (int i = 1; i <= n && ctx.Flow == Flow.Normal; i++)
            {
                ctx.Binds["loop-number"] = (double)i;
                runBlock(stmt.Children, ctx);
                if (ctx.Flow == Flow.Continue) ctx.Flow = Flow.Normal;
            }
            ctx.Binds["loop-number"] = prev;
            return;
        }

        // "all players", "terrorists", etc.
        string subject = low.StartsWith("all ") ? spec.Substring(4).Trim() : spec;
        string team = subject.ToLower();

        int teamNum = team switch
        {
            "players" or "player" => -1,
            "terrorists" or "terrorist" or "t" or "ts" => 2,
            "counter-terrorists" or "counter-terrorist" or "cts" or "ct" => 3,
            "spectators" or "spectator" => 1,
            _ => -2
        };

        if (teamNum != -2)
        {
            object? prev = ctx.Binds.GetValueOrDefault("loop-player");
            foreach (var p in Utilities.GetPlayers())
            {
                if (ctx.Flow == Flow.Stop) break;
                if (teamNum != -1 && p.TeamNum != teamNum) continue;
                ctx.Binds["loop-player"] = p;
                runBlock(stmt.Children, ctx);
                if (ctx.Flow == Flow.Continue) ctx.Flow = Flow.Normal;
            }
            ctx.Binds["loop-player"] = prev;
            return;
        }

        // "all warps", "all arenas" or anything registered
        string reg = Singularize(subject);
        if (registryNames.Contains(reg))
        {
            string key = "loop-" + LastWord(reg);
            object? prev = ctx.Binds.GetValueOrDefault(key);
            foreach (var entry in registryAll(reg).Items)
            {
                if (ctx.Flow == Flow.Stop) break;
                ctx.Binds[key] = entry;
                runBlock(stmt.Children, ctx);
                if (ctx.Flow == Flow.Continue) ctx.Flow = Flow.Normal;
            }
            ctx.Binds[key] = prev;
            return;
        }

        // loop over a {list::*}
        if (spec.StartsWith("{"))
        {
            if (eval(spec, ctx) is ListView list)
            {
                object? prevIdx = ctx.Binds.GetValueOrDefault("loop-index");
                object? prevVal = ctx.Binds.GetValueOrDefault("loop-value");
                foreach (var (idx, val) in list.Entries())
                {
                    if (ctx.Flow == Flow.Stop) break;
                    ctx.Binds["loop-index"] = idx;
                    ctx.Binds["loop-value"] = val;
                    runBlock(stmt.Children, ctx);
                    if (ctx.Flow == Flow.Continue) ctx.Flow = Flow.Normal;
                }
                ctx.Binds["loop-index"] = prevIdx;
                ctx.Binds["loop-value"] = prevVal;
            }
            return;
        }

        Console.WriteLine($"[{ModuleName}] {stmt.Line}: unknown loop '{spec}'");
    }

    private ScriptContext snapshotContext(ScriptContext ctx)
    {
        return new ScriptContext
        {
            Locals = new Dictionary<string, object?>(ctx.Locals, StringComparer.OrdinalIgnoreCase),
            Binds = new Dictionary<string, object?>(ctx.Binds, StringComparer.OrdinalIgnoreCase),
            Player = ctx.Player,
            Death = ctx.Death,
            Hurt = ctx.Hurt,
            Command = ctx.Command,
            Depth = ctx.Depth
        };
    }

    private void runLeaf(Stmt stmt, ScriptContext ctx)
    {
        string line = stmt.Text.Trim();
        int sp = line.IndexOf(' ');
        string verb = (sp < 0 ? line : line.Substring(0, sp)).ToLower();
        string rest = sp < 0 ? "" : line.Substring(sp + 1).Trim();

        switch (verb)
        {
            case "stop":
            case "return":
            case "exit":
                ctx.Flow = Flow.Stop;
                return;
            case "continue":
                ctx.Flow = Flow.Continue;
                return;
        }

        try
        {
            dispatch(verb, rest, line, ctx);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[{ModuleName}] {stmt.Line}: '{line}' -> {e.Message}");
        }
    }

    private void dispatch(string verb, string rest, string line, ScriptContext ctx)
    {
        switch (verb)
        {
            case "set": doSet(rest, ctx); return;
            case "delete": doDelete(rest, ctx); return;
            case "clear": doClear(rest, ctx); return;
            case "add": doAdd(rest, ctx); return;
            case "register": doRegister(rest, ctx); return;
            case "unregister": doUnregister(rest, ctx); return;
            case "teleport": case "tp": doTeleport(rest, ctx); return;
            case "deal": doDeal(rest, ctx); return;
            case "drop": doDrop(rest, ctx); return;
            case "commit": doCommit(rest, ctx); return;
            case "cancel": doCancel(rest, ctx); return;
            case "open": doOpen(rest, ctx); return;
            case "draw": doDraw(rest, ctx); return;
            case "kill": case "slay": doKill(rest, ctx); return;
            case "respawn": doRespawn(rest, ctx); return;
            case "kick": doKick(rest, ctx); return;
            case "strip": doStrip(rest, ctx); return;
            case "switch": doSwitch(rest, ctx); return;
            case "remove": doRemove(rest, ctx); return;
            case "give": doGive(rest, ctx); return;
            case "send": doSend(rest, ctx); return;
            case "broadcast": doBroadcast(rest, ctx); return;
            case "spawn": doSpawn(rest, ctx); return;
            case "play": doPlay(rest, ctx); return;
            case "execute": doExecute(rest, ctx); return;
            case "print":
            case "log":
                Console.WriteLine($"[{ModuleName}] {evalStr(rest, ctx)}");
                return;
            default:
                Console.WriteLine($"[{ModuleName}] unknown statement '{verb}'");
                return;
        }
    }

    private void doSet(string rest, ScriptContext ctx)
    {
        var (lhs, rhs) = SplitFirst(rest, " to ");
        if (rhs == null)
            throw new Exception("usage: set <target> to <value>");

        lhs = lhs.Trim();
        string low = lhs.ToLower();

        if (low.StartsWith("pending fake kill for "))
        {
            setPendingFakeKill(lhs.Substring("pending fake kill for ".Length).Trim(), rhs, ctx);
            return;
        }

        // special fields ur allowed to overwrite mid-handler
        if (low == "event-weapon")
        {
            if (ctx.Death != null)
                ctx.Death.Weapon = Str(eval(rhs, ctx));
            return;
        }

        if (low == "event-attacker-in-air")
        {
            if (ctx.Death != null)
                try { ctx.Death.Attackerinair = Bool(eval(rhs, ctx)); } catch { }
            return;
        }

        if (low == "damage")
        {
            if (ctx.DamageInfo != null)
                ctx.DamageInfo.Damage = (float)evalNum(rhs, ctx);
            return;
        }

        // "thing's prop"
        int apos = FindPossessive(lhs);
        if (apos >= 0)
        {
            string who = lhs.Substring(0, apos).Trim();
            string prop = lhs.Substring(apos + 2).Trim();
            setProperty(eval(who, ctx), prop.ToLower(), eval(rhs, ctx), ctx);
            return;
        }

        if (lhs.StartsWith("{"))
        {
            setVar(varKey(lhs, ctx), eval(rhs, ctx), ctx);
            return;
        }

        throw new Exception($"cannot assign to '{lhs}'");
    }

    private void doDelete(string rest, ScriptContext ctx)
    {
        string arg = rest.Trim();

        if (arg.ToLower().StartsWith("pending fake kill for "))
        {
            int uid = ToInt(eval(arg.Substring("pending fake kill for ".Length).Trim(), ctx));
            PendingFakeKills.Remove(uid);
            return;
        }

        if (!arg.StartsWith("{"))
            throw new Exception("usage: delete {var}");
        removeVar(varKey(arg, ctx), ctx);
    }

    private void doClear(string rest, ScriptContext ctx)
    {
        string arg = rest.Trim();
        if (!arg.StartsWith("{"))
            throw new Exception("usage: clear {list::*}");
        removeVar(varKey(arg, ctx), ctx);
    }

    private void doAdd(string rest, ScriptContext ctx)
    {
        var (val, dest) = SplitFirst(rest, " to ");
        if (dest == null || !dest.Trim().StartsWith("{"))
            throw new Exception("usage: add <value> to {list::*}");

        string key = varKey(dest.Trim(), ctx);
        if (!key.EndsWith("::*"))
            throw new Exception("usage: add <value> to {list::*}");

        // find the next free index in the list
        string prefix = key.Substring(0, key.Length - 1);
        var store = storeFor(key, ctx);
        int next = 1;
        foreach (var k in store.Keys)
        {
            if (!k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            string seg = k.Substring(prefix.Length);
            int cut = seg.IndexOf("::", StringComparison.Ordinal);
            if (cut >= 0) seg = seg.Substring(0, cut);
            if (int.TryParse(seg, out int num) && num >= next) next = num + 1;
        }

        store[prefix + next] = eval(val, ctx);
        markDirty(key);
    }

    private void doRegister(string rest, ScriptContext ctx)
    {
        var (phrase, assigns) = SplitFirst(rest, " with ");
        if (assigns == null)
            throw new Exception("usage: register <name> with handle <h>, <field> <value>, ...");

        string name = Singularize(phrase.Trim());
        var entry = new RegistryEntry();

        foreach (var chunk in SplitCommas(assigns))
        {
            string piece = chunk.Trim();
            if (piece.ToLower().StartsWith("and "))
                piece = piece.Substring(4).Trim();
            if (piece.Length == 0)
                continue;

            var (field, valExpr) = SplitFieldValue(piece);
            if (field.Length == 0 || valExpr.Length == 0)
                continue;

            entry.Fields[field] = eval(valExpr, ctx);
        }

        entry.Handle = entry.Fields.TryGetValue("handle", out var h) ? ToHandle(h) : nint.Zero;
        registryRegister(name, entry);
    }

    private void doUnregister(string rest, ScriptContext ctx)
    {
        var (phrase, handleExpr) = SplitFirst(rest, " with handle ");
        if (handleExpr == null)
            throw new Exception("usage: unregister <name> with handle <h>");

        registryRemove(Singularize(phrase.Trim()), ToHandle(eval(handleExpr, ctx)));
    }

    private void setPendingFakeKill(string userExpr, string rhs, ScriptContext ctx)
    {
        int uid = ToInt(eval(userExpr, ctx));
        string value = rhs.Trim();
        if (value.ToLower().StartsWith("weapon "))
            value = value.Substring("weapon ".Length).Trim();

        var (wpnExpr, airExpr) = SplitFirst(value, " and in air ");
        string weapon = Str(eval(wpnExpr, ctx));
        bool inAir = airExpr != null && Bool(eval(airExpr, ctx));
        PendingFakeKills[uid] = (weapon, inAir);
    }

    private void doTeleport(string rest, ScriptContext ctx)
    {
        var (who, tail) = SplitFirst(rest, " to ");
        if (tail == null)
            throw new Exception("usage: teleport <entity> to <pos> with angles <ang> and velocity <vel>");

        string posExpr = tail;
        string? angExpr = null;
        string? velExpr = null;

        // optional "+ with angles <angle> and velocity <velocity>"
        var (posPart, afterPos) = SplitFirst(tail, " with angles ");
        if (afterPos != null)
        {
            posExpr = posPart;
            var (ang, vel) = SplitFirst(afterPos, " and velocity ");
            angExpr = ang;
            velExpr = vel;
        }

        var target = eval(who, ctx);
        VectorCS? pos = toTeleportVector(posExpr, ctx);
        QAngle? angle = toTeleportAngle(angExpr, ctx);
        VectorCS? velo = toTeleportVector(velExpr, ctx);

        var ent = toWeapon(target);
        if (ent != null && ent.IsValid)
            ent.Teleport(pos, angle, velo);
    }

    private void doDeal(string rest, ScriptContext ctx)
    {
        const string head = "schema take damage ";
        string body = rest.Trim();
        if (!body.ToLower().StartsWith(head))
            throw new Exception("usage: deal schema take damage <n> from <a> to <b>");
        body = body.Substring(head.Length);

        var (amt, afterAmt) = SplitFirst(body, " from ");
        if (afterAmt == null)
            throw new Exception("usage: deal schema take damage <n> from <a> to <b>");
        var (fromExpr, toExpr) = SplitFirst(afterAmt, " to ");
        if (toExpr == null)
            throw new Exception("usage: deal schema take damage <n> from <a> to <b>");

        int dmg = (int)Math.Round(evalNum(amt, ctx));
        var attacker = eval(fromExpr, ctx) as CCSPlayerController;
        var victim = eval(toExpr, ctx) as CCSPlayerController;
        if (victim != null)
            TakeFakeDamage(attacker, victim, dmg);
    }

    private void doDrop(string rest, ScriptContext ctx)
    {
        string arg = rest.Trim();
        const string tail = "'s active weapon";
        if (arg.ToLower().EndsWith(tail))
            arg = arg.Substring(0, arg.Length - tail.Length).Trim();

        if (eval(arg, ctx) is CCSPlayerController p && p.IsValid)
            p.DropActiveWeapon();
    }

    private void doCommit(string rest, ScriptContext ctx)
    {
        string arg = rest.Trim();
        if (arg.ToLower().StartsWith("suicide "))
            arg = arg.Substring("suicide ".Length).Trim();
        else if (arg.ToLower() == "suicide")
            arg = "player";

        if (eval(arg, ctx) is CCSPlayerController p && p.IsValid)
            p.CommitSuicide(true, true);
    }

    private void doKill(string rest, ScriptContext ctx)
    {
        if (toController(eval(rest.Trim(), ctx)) is CCSPlayerController p && p.IsValid)
            p.CommitSuicide(true, true);
    }

    private void doRespawn(string rest, ScriptContext ctx)
    {
        if (toController(eval(rest.Trim(), ctx)) is CCSPlayerController p && p.IsValid)
            p.Respawn();
    }

    private void doKick(string rest, ScriptContext ctx)
    {
        if (toController(eval(rest.Trim(), ctx)) is CCSPlayerController p && p.IsValid && p.UserId.HasValue)
            Server.ExecuteCommand($"kickid {p.UserId.Value}");
    }

    private void doStrip(string rest, ScriptContext ctx)
    {
        string arg = rest.Trim();
        if (arg.ToLower().StartsWith("weapons from "))
            arg = arg.Substring("weapons from ".Length).Trim();
        else if (arg.ToLower().StartsWith("from "))
            arg = arg.Substring("from ".Length).Trim();

        if (toController(eval(arg, ctx)) is not CCSPlayerController p || !p.IsValid)
            return;

        var guns = p.PlayerPawn?.Value?.WeaponServices?.MyWeapons;
        if (guns == null)
            return;

        foreach (var handle in guns)
        {
            var w = handle.Value;
            if (w != null && w.IsValid)
                w.Remove();
        }
    }

    private void doSwitch(string rest, ScriptContext ctx)
    {
        var (who, teamExpr) = SplitFirst(rest, " to team ");
        if (teamExpr == null)
            throw new Exception("usage: switch <player> to team <n>");

        if (toController(eval(who, ctx)) is CCSPlayerController p && p.IsValid)
            p.SwitchTeam((CsTeam)ToInt(eval(teamExpr, ctx)));
    }

    private void doRemove(string rest, ScriptContext ctx)
    {
        var w = toWeapon(eval(rest.Trim(), ctx));
        if (w != null && w.IsValid)
            w.Remove();
    }

    private void doGive(string rest, ScriptContext ctx)
    {
        string body = rest.Trim();
        const string head = "named item ";
        if (body.ToLower().StartsWith(head))
            body = body.Substring(head.Length);

        var (itemExpr, toExpr) = SplitFirst(body, " to ");
        if (toExpr == null)
            throw new Exception("usage: give named item \"<item>\" to <player>");

        string item = Str(eval(itemExpr, ctx));
        if (toController(eval(toExpr, ctx)) is CCSPlayerController p && p.IsValid)
            p.GiveNamedItem(item);
    }

    private void doSend(string rest, ScriptContext ctx)
    {
        string body = rest.Trim();
        string low = body.ToLower();

        string? mode;
        if (low.StartsWith("center html ")) { mode = "html"; body = body.Substring("center html ".Length); }
        else if (low.StartsWith("center alert ")) { mode = "alert"; body = body.Substring("center alert ".Length); }
        else if (low.StartsWith("center ")) { mode = "center"; body = body.Substring("center ".Length); }
        else if (low.StartsWith("chat ")) { mode = "chat"; body = body.Substring("chat ".Length); }
        else if (low.StartsWith("console ")) { mode = "console"; body = body.Substring("console ".Length); }
        else throw new Exception("usage: send center html|center alert|center|chat|console \"<text>\" to <player>");

        var (msgExpr, toExpr) = SplitFirst(body, " to ");
        if (toExpr == null)
            throw new Exception("usage: send ... to <player>");

        string text = Str(eval(msgExpr, ctx));
        if (toController(eval(toExpr, ctx)) is not CCSPlayerController p || !p.IsValid)
            return;

        switch (mode)
        {
            case "html": p.PrintToCenterHtml(text); break;
            case "alert": p.PrintToCenterAlert(text); break;
            case "center": p.PrintToCenter(text); break;
            case "console": p.PrintToConsole(text); break;
            default: p.PrintToChat(text); break;
        }
    }

    private void doBroadcast(string rest, ScriptContext ctx)
    {
        string body = rest.Trim();
        if (body.ToLower().StartsWith("chat "))
            body = body.Substring("chat ".Length);
        Server.PrintToChatAll(Str(eval(body, ctx)));
    }

    private void doSpawn(string rest, ScriptContext ctx)
    {
        string body = rest.Trim();
        if (body.ToLower().StartsWith("particle "))
            body = body.Substring("particle ".Length);
        else
            throw new Exception("usage: spawn particle \"<path>\" at <vector> [for <n> seconds]");

        var (pathExpr, afterPath) = SplitFirst(body, " at ");
        if (afterPath == null)
            throw new Exception("usage: spawn particle \"<path>\" at <vector> [for <n> seconds]");

        string posExpr = afterPath;
        double life = 0;
        var (posPart, durPart) = SplitFirst(afterPath, " for ");
        if (durPart != null)
        {
            posExpr = posPart;
            string dur = durPart.Trim();
            foreach (var unit in new[] { " seconds", " second", " secs", " sec" })
                if (dur.ToLower().EndsWith(unit)) { dur = dur.Substring(0, dur.Length - unit.Length).Trim(); break; }
            life = evalNum(dur, ctx);
        }

        string path = Str(eval(pathExpr, ctx));
        var at = ToVec(eval(posExpr, ctx));

        var particle = Utilities.CreateEntityByName<CParticleSystem>("info_particle_system");
        if (particle == null)
            return;

        particle.EffectName = path;
        particle.StartActive = true;
        particle.Teleport(new VectorCS(at.X, at.Y, at.Z), new QAngle(0, 0, 0), new VectorCS(0, 0, 0));
        particle.DispatchSpawn();
        particle.AcceptInput("Start", null, null, "", 0);

        if (life > 0)
            AddTimer((float)life, () => { if (particle.IsValid) particle.Remove(); });
    }

    private void doPlay(string rest, ScriptContext ctx)
    {
        string body = rest.Trim();
        if (body.ToLower().StartsWith("sound "))
            body = body.Substring("sound ".Length);
        else
            throw new Exception("usage: play sound \"<path>\" to <player>|all");

        var (soundExpr, toExpr) = SplitFirst(body, " to ");
        if (toExpr == null)
            throw new Exception("usage: play sound \"<path>\" to <player>|all");

        string path = Str(eval(soundExpr, ctx));
        string dest = toExpr.Trim().ToLower();

        if (dest == "all" || dest == "everyone")
        {
            foreach (var p in Utilities.GetPlayers())
                emitSound(p, path);
            return;
        }

        if (toController(eval(toExpr, ctx)) is CCSPlayerController target && target.IsValid)
            emitSound(target, path);
    }

    private static void emitSound(CCSPlayerController player, string path)
    {
        var pawn = player.PlayerPawn?.Value;
        if (pawn == null || !pawn.IsValid)
            return;
        pawn.EmitSound(path, new RecipientFilter(new[] { player }), 1.0f, 1.0f);
    }

    private void doExecute(string rest, ScriptContext ctx)
    {
        string body = rest.Trim();

        if (body.ToLower().StartsWith("client command "))
        {
            var (cmdExpr, forExpr) = SplitFirst(body.Substring("client command ".Length), " for ");
            string cmd = Str(eval(cmdExpr, ctx));
            if (forExpr != null && toController(eval(forExpr, ctx)) is CCSPlayerController p && p.IsValid)
                p.ExecuteClientCommand(cmd);
            return;
        }

        if (body.ToLower().StartsWith("command "))
            body = body.Substring("command ".Length);
        Server.ExecuteCommand(Str(eval(body, ctx)));
    }

    private void startNamedTimer(Stmt stmt, ScriptContext ctx)
    {
        string spec = stmt.Text;
        bool repeat;
        string namePart, schedPart;

        int every = spec.IndexOf(" every ", StringComparison.OrdinalIgnoreCase);
        int after = spec.IndexOf(" after ", StringComparison.OrdinalIgnoreCase);
        if (every >= 0) { namePart = spec.Substring(0, every); schedPart = spec.Substring(every + 7); repeat = true; }
        else if (after >= 0) { namePart = spec.Substring(0, after); schedPart = spec.Substring(after + 7); repeat = false; }
        else throw new Exception("usage: start timer \"<name>\" every|after <n> seconds");

        string name = evalStr(namePart, ctx);
        double secs = parseDuration(schedPart.Trim());
        var snap = snapshotContext(ctx);
        var body = stmt.Children;

        // replace timer already running under this name
        if (namedTimers.TryGetValue(name, out var existing))
            existing.Kill();

        var timer = AddTimer((float)secs, () =>
        {
            try { runBlock(body, snapshotContext(snap)); }
            catch (Exception e) { Console.WriteLine($"[{ModuleName}] timer '{name}' error: {e.Message}"); }
        }, repeat ? TimerFlags.REPEAT : null);

        namedTimers[name] = timer;
    }

    private void doCancel(string rest, ScriptContext ctx)
    {
        string arg = rest.Trim();

        if (arg.Equals("damage", StringComparison.OrdinalIgnoreCase))
        {
            ctx.DamageCancelled = true;
            return;
        }

        if (arg.ToLower().StartsWith("timer "))
        {
            string name = evalStr(arg.Substring("timer ".Length).Trim(), ctx);
            if (namedTimers.TryGetValue(name, out var timer))
            {
                timer.Kill();
                namedTimers.Remove(name);
            }
            return;
        }

        throw new Exception("usage: cancel damage | cancel timer \"<name>\"");
    }

    private void doOpen(string rest, ScriptContext ctx)
    {
        string body = rest.Trim();
        bool html = false;

        if (body.ToLower().StartsWith("html menu ")) { html = true; body = body.Substring("html menu ".Length); }
        else if (body.ToLower().StartsWith("chat menu ")) { body = body.Substring("chat menu ".Length); }
        else if (body.ToLower().StartsWith("menu ")) { body = body.Substring("menu ".Length); }
        else throw new Exception("usage: open [chat|html] menu \"<name>\" for <player>");

        var (nameExpr, forExpr) = SplitFirst(body, " for ");
        if (forExpr == null)
            throw new Exception("usage: open [chat|html] menu \"<name>\" for <player>");

        string name = evalStr(nameExpr, ctx);
        if (!menuDefs.TryGetValue(name, out var def))
            return;
        if (toController(eval(forExpr, ctx)) is CCSPlayerController player && player.IsValid)
            openMenu(def, player, html);
    }

    private void openMenu(MenuDef def, CCSPlayerController player, bool html)
    {
        if (html)
        {
            var menu = new CenterHtmlMenu(def.Title, this);
            foreach (var opt in def.Options)
            {
                var body = opt.Body;
                menu.AddMenuOption(opt.Display, (p, o) => runMenuOption(body, p), false);
            }
            MenuManager.OpenCenterHtmlMenu(this, player, menu);
        }
        else
        {
            var menu = new ChatMenu(def.Title);
            foreach (var opt in def.Options)
            {
                var body = opt.Body;
                menu.AddMenuOption(opt.Display, (p, o) => runMenuOption(body, p), false);
            }
            MenuManager.OpenChatMenu(player, menu);
        }
    }

    private void runMenuOption(List<Stmt> body, CCSPlayerController player)
    {
        var ctx = new ScriptContext { Player = player };
        ctx.Binds["player"] = player;
        ctx.Binds["sender"] = player;
        try
        {
            runBlock(body, ctx);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[{ModuleName}] menu option error: {e.Message}");
        }
    }

    private void doDraw(string rest, ScriptContext ctx)
    {
        string body = rest.Trim();
        string low = body.ToLower();

        if (low.StartsWith("text "))
        {
            drawText(body.Substring(5).Trim(), ctx);
            return;
        }

        if (!low.StartsWith("beam "))
            throw new Exception("usage: draw beam from <a> to <b> ... | draw text \"<msg>\" at <pos> [size <n>] [color <r> <g> <b>] [for <n> seconds]");
        body = body.Substring("beam ".Length).Trim();

        if (body.ToLower().StartsWith("from "))
            body = body.Substring("from ".Length);

        var (fromExpr, rem) = SplitFirst(body, " to ");
        if (rem == null)
            throw new Exception("usage: draw beam from <a> to <b> ...");

        double life = 0;
        var (beforeDur, durPart) = SplitFirst(rem, " for ");
        if (durPart != null) { rem = beforeDur; life = parseDuration(durPart.Trim()); }

        string? colorExpr = null;
        var (beforeColor, colorPart) = SplitFirst(rem, " color ");
        if (colorPart != null) { rem = beforeColor; colorExpr = colorPart; }

        string? widthExpr = null;
        var (toExpr, widthPart) = SplitFirst(rem, " width ");
        if (widthPart != null) { rem = toExpr; widthExpr = widthPart; }

        var start = ToVec(eval(fromExpr, ctx));
        var end = ToVec(eval(rem, ctx));

        float width = widthExpr != null ? (float)evalNum(widthExpr, ctx) : 2.0f;
        Color color = Color.FromArgb(255, 255, 255, 255);
        if (colorExpr != null)
        {
            var rgb = colorExpr.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (rgb.Length >= 3)
                color = Color.FromArgb(255, (int)evalNum(rgb[0], ctx), (int)evalNum(rgb[1], ctx), (int)evalNum(rgb[2], ctx));
        }

        var beam = Utilities.CreateEntityByName<CBeam>("beam");
        if (beam == null)
            return;

        beam.Width = width;
        beam.EndWidth = width;
        beam.Render = color;
        beam.Teleport(new VectorCS(start.X, start.Y, start.Z), new QAngle(0, 0, 0), new VectorCS(0, 0, 0));
        beam.EndPos.X = end.X;
        beam.EndPos.Y = end.Y;
        beam.EndPos.Z = end.Z;
        beam.DispatchSpawn();

        if (life > 0)
            AddTimer((float)life, () => { if (beam.IsValid) beam.Remove(); });
    }

    private void drawText(string rest, ScriptContext ctx)
    {
        var (msgExpr, afterMsg) = SplitFirst(rest, " at ");
        if (afterMsg == null)
            throw new Exception("usage: draw text \"<msg>\" at <pos> [size <n>] [color <r> <g> <b>] [for <n> seconds]");

        string rem = afterMsg;

        double life = 0;
        var (beforeDur, durPart) = SplitFirst(rem, " for ");
        if (durPart != null) { rem = beforeDur; life = parseDuration(durPart.Trim()); }

        string? colorExpr = null;
        var (beforeColor, colorPart) = SplitFirst(rem, " color ");
        if (colorPart != null) { rem = beforeColor; colorExpr = colorPart; }

        string? sizeExpr = null;
        var (posPart, sizePart) = SplitFirst(rem, " size ");
        if (sizePart != null) { rem = posPart; sizeExpr = sizePart; }

        string msg = Str(eval(msgExpr, ctx));
        var pos = ToVec(eval(rem, ctx));

        float size = sizeExpr != null ? (float)evalNum(sizeExpr, ctx) : 42.0f;
        Color color = Color.FromArgb(255, 255, 255, 255);
        if (colorExpr != null)
        {
            var rgb = colorExpr.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (rgb.Length >= 3)
                color = Color.FromArgb(255, (int)evalNum(rgb[0], ctx), (int)evalNum(rgb[1], ctx), (int)evalNum(rgb[2], ctx));
        }

        var text = Utilities.CreateEntityByName<CPointWorldText>("point_worldtext");
        if (text == null)
            return;

        text.MessageText = msg;
        text.Enabled = true;
        text.FontName = "Arial";
        text.FontSize = size;
        text.Color = color;
        text.WorldUnitsPerPx = 0.1f;
        text.DrawBackground = false;
        text.JustifyHorizontal = PointWorldTextJustifyHorizontal_t.POINT_WORLD_TEXT_JUSTIFY_HORIZONTAL_CENTER;
        text.JustifyVertical = PointWorldTextJustifyVertical_t.POINT_WORLD_TEXT_JUSTIFY_VERTICAL_CENTER;
        text.ReorientMode = PointWorldTextReorientMode_t.POINT_WORLD_TEXT_REORIENT_AROUND_UP;
        text.DispatchSpawn();
        text.Teleport(new VectorCS(pos.X, pos.Y, pos.Z), new QAngle(0, 0, 0), new VectorCS(0, 0, 0));

        if (life > 0)
            AddTimer((float)life, () => { if (text.IsValid) text.Remove(); });
    }
}
