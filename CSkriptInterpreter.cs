using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Entities.Constants;
using CounterStrikeSharp.API.Modules.Extensions;
using CounterStrikeSharp.API.Modules.Menu;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API.Modules.Utils;
using CounterStrikeSharp.API.ValveConstants.Protobuf;
using System.Diagnostics;
using System.Drawing;
using System.Numerics;
using VectorCS = CounterStrikeSharp.API.Modules.Utils.Vector;

namespace CSkript;

public partial class CSkript
{
    private void runTrigger(Trigger trigger, ScriptContext context)
    {
        context.Source = trigger.Source;
        long start = perfEnabled ? Stopwatch.GetTimestamp() : 0;
        try
        {
            runBlock(trigger.Body, context);
        }
        catch (Exception e)
        {
            Console.WriteLine($"CSkript {trigger.Source}:{trigger.Line}: runtime error: {e.Message}");
        }
        finally
        {
            if (perfEnabled)
            {
                long elapsed = Stopwatch.GetTimestamp() - start;
                string key = $"{trigger.Source}:{trigger.Kind}" + (trigger.Name.Length > 0 ? $"({trigger.Name})" : "");
                if (perfStats.TryGetValue(key, out var cur))
                    perfStats[key] = (cur.ticks + elapsed, cur.calls + 1);
                else
                    perfStats[key] = (elapsed, 1);
            }
        }
    }

    public object? invokeFunction(string name, List<object?> args, ScriptContext caller)
    {
        if (!functionTriggers.TryGetValue(name, out var fn))
            return null;
        if (caller.Depth >= 32)
            throw new Exception("recursion depth limit reached");

        var context = new ScriptContext { Player = caller.Player, Depth = caller.Depth + 1 };
        context.Binds["player"] = caller.Player;
        for (int i = 0; i < args.Count; i++)
            context.Binds[$"arg {i + 1}"] = args[i];
        context.Binds["arg-count"] = (double)args.Count;
        runTrigger(fn, context);
        return context.ReturnValue;
    }

    private void runBlock(List<Stmt> stmts, ScriptContext context)
    {
        for (int i = 0; i < stmts.Count; i++)
        {
            if (context.Flow != Flow.Normal)
                return;

            var s = stmts[i];

            switch (s.Kind)
            {
                case StmtKind.If:
                {
                    if (evalBool(s.Cond, s.Text, context))
                    {
                        runBlock(s.Children, context);
                    }
                    else if (s.ElseBranches != null)
                    {
                        for (int j = 0; j < s.ElseBranches.Count; j++)
                        {
                            var branch = s.ElseBranches[j];
                            if (branch.Kind == StmtKind.Else || evalBool(branch.Cond, branch.Text, context))
                            {
                                runBlock(branch.Children, context);
                                break;
                            }
                        }
                    }
                    break;
                }

                case StmtKind.ElseIf:
                case StmtKind.Else:
                    break;

                case StmtKind.Loop:
                    runLoop(s, context);
                    break;

                case StmtKind.While:
                {
                    int guard = 0;
                    while (context.Flow == Flow.Normal && guard++ < 10000 && evalBool(s.Cond, s.Text, context))
                    {
                        runBlock(s.Children, context);
                        if (context.Flow == Flow.Continue) context.Flow = Flow.Normal;
                        else if (context.Flow == Flow.Break) { context.Flow = Flow.Normal; break; }
                    }
                    break;
                }

                case StmtKind.NextFrame:
                {
                    var snap = snapshotContext(context);
                    var body = s.Children;
                    Server.NextFrame(() =>
                    {
                        try
                        {
                            runBlock(body, snap);
                        }
                        catch (Exception e)
                        {
                            Console.WriteLine($"CSkript next frame error: {e.Message}");
                        }
                    });
                    break;
                }

                case StmtKind.NextWorldUpdate:
                {
                    var snap = snapshotContext(context);
                    var body = s.Children;
                    Server.NextWorldUpdate(() =>
                    {
                        try
                        {
                            runBlock(body, snap);
                        }
                        catch (Exception e)
                        {
                            Console.WriteLine($"CSkript next world update error: {e.Message}");
                        }
                    });
                    break;
                }

                case StmtKind.RunOnTick:
                {
                    var snap = snapshotContext(context);
                    var body = s.Children;
                    int tick = ToInt(s.Cond != null ? s.Cond.Eval(this, context) : eval(s.Text, context));
                    Server.RunOnTick(tick, () =>
                    {
                        try
                        {
                            runBlock(body, snap);
                        }
                        catch (Exception e)
                        {
                            Console.WriteLine($"CSkript run on tick error: {e.Message}");
                        }
                    });
                    break;
                }

                case StmtKind.After:
                {
                    var snap = snapshotContext(context);
                    var body = s.Children;
                    double delay = s.Delay >= 0 ? s.Delay : evalDuration(s.Text, context);
                    AddTimer((float)Math.Max(0.001, delay), () =>
                    {
                        try
                        {
                            runBlock(body, snap);
                        }
                        catch (Exception e)
                        {
                            Console.WriteLine($"CSkript delayed block error: {e.Message}");
                        }
                    });
                    break;
                }

                case StmtKind.Timer:
                    startNamedTimer(s, context);
                    break;

                default:
                    runLeaf(s, context);
                    break;
            }
        }
    }

    private void runLoop(Stmt stmt, ScriptContext context)
    {
        string spec = stmt.Text.Trim();
        string low = spec.ToLower();

        if (low.EndsWith(" times") || low == "times")
        {
            string nExpr = spec.Substring(0, spec.Length - 5).Trim();
            int n = (int)Math.Round(evalNum(nExpr, context));
            object? prev = context.Binds.GetValueOrDefault("loop-number");
            for (int i = 1; i <= n && context.Flow == Flow.Normal; i++)
            {
                context.Binds["loop-number"] = (double)i;
                runBlock(stmt.Children, context);
                if (context.Flow == Flow.Continue) context.Flow = Flow.Normal;
                        else if (context.Flow == Flow.Break) { context.Flow = Flow.Normal; break; }
            }
            context.Binds["loop-number"] = prev;
            return;
        }

        string subject = low.StartsWith("all ") ? spec.Substring(4).Trim() : spec;
        string subLow = subject.ToLower();

        if (subLow.StartsWith("weapons of "))
        {
            var p = toController(eval(subject.Substring("weapons of ".Length).Trim(), context));
            var guns = p?.PlayerPawn?.Value?.WeaponServices?.MyWeapons;
            if (guns != null)
            {
                object? prevW = context.Binds.GetValueOrDefault("loop-weapon");
                foreach (var handle in guns)
                {
                    if (context.Flow == Flow.Stop) break;
                    var w = handle.Value;
                    if (w == null || !w.IsValid) continue;
                    context.Binds["loop-weapon"] = w;
                    runBlock(stmt.Children, context);
                    if (context.Flow == Flow.Continue) context.Flow = Flow.Normal;
                        else if (context.Flow == Flow.Break) { context.Flow = Flow.Normal; break; }
                }
                context.Binds["loop-weapon"] = prevW;
            }
            return;
        }

        if (subLow == "projectiles")
        {
            var projNames = new[] { "hegrenade_projectile", "flashbang_projectile", "smokegrenade_projectile", "molotov_projectile", "decoy_projectile" };
            var list = new List<CBaseEntity>();
            foreach (var pn in projNames)
                list.AddRange(Utilities.FindAllEntitiesByDesignerName<CBaseEntity>(pn).Where(e => e.IsValid));
            object? prevP = context.Binds.GetValueOrDefault("loop-entity");
            foreach (var ent in list)
            {
                if (context.Flow == Flow.Stop) break;
                if (!ent.IsValid) continue;
                context.Binds["loop-entity"] = ent;
                runBlock(stmt.Children, context);
                if (context.Flow == Flow.Continue) context.Flow = Flow.Normal;
                        else if (context.Flow == Flow.Break) { context.Flow = Flow.Normal; break; }
            }
            context.Binds["loop-entity"] = prevP;
            return;
        }

        if (subLow == "entities" || subLow.StartsWith("entities of "))
        {
            IEnumerable<CBaseEntity> ents;
            if (subLow.StartsWith("entities of "))
            {
                string dname = evalStr(subject.Substring("entities of ".Length).Trim(), context);
                ents = Utilities.FindAllEntitiesByDesignerName<CBaseEntity>(dname);
            }
            else
            {
                ents = Utilities.GetAllEntities().Where(e => e.IsValid).Select(e => new CBaseEntity(e.Handle));
            }
            object? prevE = context.Binds.GetValueOrDefault("loop-entity");
            foreach (var ent in ents.ToList())
            {
                if (context.Flow == Flow.Stop) break;
                if (!ent.IsValid) continue;
                context.Binds["loop-entity"] = ent;
                runBlock(stmt.Children, context);
                if (context.Flow == Flow.Continue) context.Flow = Flow.Normal;
                        else if (context.Flow == Flow.Break) { context.Flow = Flow.Normal; break; }
            }
            context.Binds["loop-entity"] = prevE;
            return;
        }

        if (subLow.StartsWith("players within ") || subLow.StartsWith("alive players within ") || subLow.StartsWith("entities within "))
        {
            bool entitiesMode = subLow.StartsWith("entities within ");
            bool aliveOnly = subLow.StartsWith("alive players within ");
            string tail = entitiesMode
                ? subject.Substring("entities within ".Length)
                : aliveOnly
                    ? subject.Substring("alive players within ".Length)
                    : subject.Substring("players within ".Length);
            var (radExpr, posExpr) = SplitFirst(tail, " of ");
            if (posExpr == null)
            {
                Console.WriteLine($"CSkript {stmt.Line}: usage: loop [all] [alive] players|entities within <radius> of <pos>");
                return;
            }
            float radius = (float)evalNum(radExpr, context);
            Vector3 center = ToVec(eval(posExpr, context));
            object? prevDist = context.Binds.GetValueOrDefault("loop-distance");

            if (entitiesMode)
            {
                object? prevE = context.Binds.GetValueOrDefault("loop-entity");
                foreach (var raw in Utilities.GetAllEntities().ToList())
                {
                    if (context.Flow == Flow.Stop) break;
                    if (!raw.IsValid) continue;
                    var ent = new CBaseEntity(raw.Handle);
                    var o = ent.AbsOrigin;
                    if (o == null) continue;
                    float dist = Vector3.Distance(center, new Vector3(o.X, o.Y, o.Z));
                    if (dist > radius) continue;
                    context.Binds["loop-entity"] = ent;
                    context.Binds["loop-distance"] = (double)dist;
                    runBlock(stmt.Children, context);
                    if (context.Flow == Flow.Continue) context.Flow = Flow.Normal;
                        else if (context.Flow == Flow.Break) { context.Flow = Flow.Normal; break; }
                }
                context.Binds["loop-entity"] = prevE;
            }
            else
            {
                object? prevP = context.Binds.GetValueOrDefault("loop-player");
                foreach (var p in Utilities.GetPlayers())
                {
                    if (context.Flow == Flow.Stop) break;
                    if (!p.IsValid || (aliveOnly && !p.PawnIsAlive)) continue;
                    var o = p.PlayerPawn?.Value?.AbsOrigin;
                    if (o == null) continue;
                    float dist = Vector3.Distance(center, new Vector3(o.X, o.Y, o.Z));
                    if (dist > radius) continue;
                    context.Binds["loop-player"] = p;
                    context.Binds["loop-distance"] = (double)dist;
                    runBlock(stmt.Children, context);
                    if (context.Flow == Flow.Continue) context.Flow = Flow.Normal;
                        else if (context.Flow == Flow.Break) { context.Flow = Flow.Normal; break; }
                }
                context.Binds["loop-player"] = prevP;
            }
            context.Binds["loop-distance"] = prevDist;
            return;
        }

        if (subLow == "alive players" || subLow == "dead players" || subLow == "bots" || subLow == "humans")
        {
            object? prevP = context.Binds.GetValueOrDefault("loop-player");
            foreach (var p in Utilities.GetPlayers())
            {
                if (context.Flow == Flow.Stop) break;
                if (!p.IsValid) continue;
                if (subLow == "alive players" && !p.PawnIsAlive) continue;
                if (subLow == "dead players" && p.PawnIsAlive) continue;
                if (subLow == "bots" && !p.IsBot) continue;
                if (subLow == "humans" && (p.IsBot || p.IsHLTV)) continue;
                context.Binds["loop-player"] = p;
                runBlock(stmt.Children, context);
                if (context.Flow == Flow.Continue) context.Flow = Flow.Normal;
                        else if (context.Flow == Flow.Break) { context.Flow = Flow.Normal; break; }
            }
            context.Binds["loop-player"] = prevP;
            return;
        }

        int teamNum = subLow switch
        {
            "players" or "player" => -1,
            "terrorists" or "terrorist" or "t" or "ts" => 2,
            "counter-terrorists" or "counter-terrorist" or "cts" or "ct" => 3,
            "spectators" or "spectator" => 1,
            _ => -2
        };

        if (teamNum != -2)
        {
            object? prev = context.Binds.GetValueOrDefault("loop-player");
            foreach (var p in Utilities.GetPlayers())
            {
                if (context.Flow == Flow.Stop) break;
                if (teamNum != -1 && p.TeamNum != teamNum) continue;
                context.Binds["loop-player"] = p;
                runBlock(stmt.Children, context);
                if (context.Flow == Flow.Continue) context.Flow = Flow.Normal;
                        else if (context.Flow == Flow.Break) { context.Flow = Flow.Normal; break; }
            }
            context.Binds["loop-player"] = prev;
            return;
        }

        string reg = Singularize(subject);
        if (registryNames.Contains(reg))
        {
            string key = "loop-" + LastWord(reg);
            object? prev = context.Binds.GetValueOrDefault(key);
            foreach (var entry in registryAll(reg).Items)
            {
                if (context.Flow == Flow.Stop) break;
                context.Binds[key] = entry;
                runBlock(stmt.Children, context);
                if (context.Flow == Flow.Continue) context.Flow = Flow.Normal;
                        else if (context.Flow == Flow.Break) { context.Flow = Flow.Normal; break; }
            }
            context.Binds[key] = prev;
            return;
        }

        object? loopTarget = eval(spec, context);
        if (loopTarget is List<object?> dynList)
        {
            object? prevIdx = context.Binds.GetValueOrDefault("loop-index");
            object? prevVal = context.Binds.GetValueOrDefault("loop-value");
            var snap = dynList.ToList();
            for (int i = 0; i < snap.Count; i++)
            {
                if (context.Flow == Flow.Stop) break;
                context.Binds["loop-index"] = (double)i;
                context.Binds["loop-value"] = snap[i];
                runBlock(stmt.Children, context);
                if (context.Flow == Flow.Continue) context.Flow = Flow.Normal;
                else if (context.Flow == Flow.Break) { context.Flow = Flow.Normal; break; }
            }
            context.Binds["loop-index"] = prevIdx;
            context.Binds["loop-value"] = prevVal;
            return;
        }
        if (loopTarget is Dictionary<string, object?> dynMap)
        {
            object? prevIdx = context.Binds.GetValueOrDefault("loop-index");
            object? prevVal = context.Binds.GetValueOrDefault("loop-value");
            foreach (var kv in dynMap.ToList())
            {
                if (context.Flow == Flow.Stop) break;
                context.Binds["loop-index"] = kv.Key;
                context.Binds["loop-value"] = kv.Value;
                runBlock(stmt.Children, context);
                if (context.Flow == Flow.Continue) context.Flow = Flow.Normal;
                else if (context.Flow == Flow.Break) { context.Flow = Flow.Normal; break; }
            }
            context.Binds["loop-index"] = prevIdx;
            context.Binds["loop-value"] = prevVal;
            return;
        }
        if (loopTarget is ListView listView)
        {
            object? prevIdx = context.Binds.GetValueOrDefault("loop-index");
            object? prevVal = context.Binds.GetValueOrDefault("loop-value");
            foreach (var (idx, val) in listView.Entries())
            {
                if (context.Flow == Flow.Stop) break;
                context.Binds["loop-index"] = idx;
                context.Binds["loop-value"] = val;
                runBlock(stmt.Children, context);
                if (context.Flow == Flow.Continue) context.Flow = Flow.Normal;
                else if (context.Flow == Flow.Break) { context.Flow = Flow.Normal; break; }
            }
            context.Binds["loop-index"] = prevIdx;
            context.Binds["loop-value"] = prevVal;
            return;
        }

        Console.WriteLine($"CSkript {stmt.Line}: unknown loop '{spec}'");
    }

    private ScriptContext snapshotContext(ScriptContext context)
    {
        return new ScriptContext
        {
            Locals = new Dictionary<string, object?>(context.Locals, StringComparer.OrdinalIgnoreCase),
            Binds = new Dictionary<string, object?>(context.Binds, StringComparer.OrdinalIgnoreCase),
            Player = context.Player,
            Death = context.Death,
            Hurt = context.Hurt,
            Command = context.Command,
            Manifest = context.Manifest,
            Source = context.Source,
            Depth = context.Depth
        };
    }

    private void runLeaf(Stmt stmt, ScriptContext context)
    {
        string verb = stmt.Verb;
        string rest = stmt.Rest;
        string line = stmt.Text;

        switch (verb)
        {
            case "stop":
                context.Flow = Flow.Stop;
                return;
            case "exit":
                context.Flow = rest.Equals("loop", StringComparison.OrdinalIgnoreCase) ? Flow.Break : Flow.Stop;
                return;
            case "break":
                context.Flow = Flow.Break;
                return;
            case "return":
                if (rest.Length > 0)
                    context.ReturnValue = eval(rest, context);
                context.Flow = Flow.Stop;
                return;
            case "continue":
                context.Flow = Flow.Continue;
                return;
        }

        try
        {
            dispatch(verb, rest, line, context);
        }
        catch (Exception e)
        {
            Console.WriteLine($"CSkript {stmt.Line}: '{line}' -> {e.Message}");
        }
    }

    private void dispatch(string verb, string rest, string line, ScriptContext context)
    {
        switch (verb)
        {
            case "set": doSet(rest, context); return;
            case "delete": doDelete(rest, context); return;
            case "clear": doClear(rest, context); return;
            case "add": doAdd(rest, context); return;
            case "subtract": doSubtract(rest, context); return;
            case "multiply": doMultiply(rest, context); return;
            case "divide": doDivide(rest, context); return;
            case "sort": doSortList(rest, context); return;
            case "shuffle": doShuffleList(rest, context); return;
            case "reverse": doReverseList(rest, context); return;
            case "split": doSplit(rest, context); return;
            case "create": doCreate(rest, context); return;
            case "glow": doGlow(rest, context); return;
            case "unglow": doUnglow(rest, context); return;
            case "dont":
                if (rest.Trim().Equals("broadcast", StringComparison.OrdinalIgnoreCase))
                    context.DontBroadcast = true;
                return;
            case "call":
            {
                string cr = rest.Trim();
                string cl = cr.ToLower();
                if (cl.StartsWith("gamedata ")) doCallGamedata(cr.Substring(9), context);
                else if (cl.StartsWith("vfunc ")) doCallVFunc(cr.Substring(6), context);
                else doCall(rest, context);
                return;
            }
            case "register": doRegister(rest, context); return;
            case "unregister": doUnregister(rest, context); return;
            case "teleport": case "tp": doTeleport(rest, context); return;
            case "deal": doDeal(rest, context); return;
            case "drop": doDrop(rest, context); return;
            case "commit": doCommit(rest, context); return;
            case "cancel": doCancel(rest, context); return;
            case "open": doOpen(rest, context); return;
            case "close": doClose(rest, context); return;
            case "draw": doDraw(rest, context); return;
            case "kill": case "slay": doKill(rest, context); return;
            case "respawn": doRespawn(rest, context); return;
            case "kick": doKick(rest, context); return;
            case "ban": doBan(rest, context); return;
            case "disconnect": doDisconnect(rest, context); return;
            case "strip": doStrip(rest, context); return;
            case "switch": doSwitch(rest, context); return;
            case "change": doChange(rest, context); return;
            case "remove": doRemove(rest, context); return;
            case "give": doGive(rest, context); return;
            case "equip": doEquip(rest, context); return;
            case "refill": doRefill(rest, context); return;
            case "send": doSend(rest, context); return;
            case "broadcast": doBroadcast(rest, context); return;
            case "spawn": doSpawn(rest, context); return;
            case "dispatch": doDispatchSpawn(rest, context); return;
            case "hud": doHud(rest, context); return;
            case "play": doPlay(rest, context); return;
            case "execute": doExecute(rest, context); return;
            case "freeze": doFreeze(rest, context, true); return;
            case "unfreeze": doFreeze(rest, context, false); return;
            case "noclip": doNoclip(rest, context, true); return;
            case "unnoclip": doNoclip(rest, context, false); return;
            case "blind": doBlind(rest, context); return;
            case "unblind": doUnblind(rest, context); return;
            case "slap": doSlap(rest, context); return;
            case "heal": doHeal(rest, context); return;
            case "push": doPush(rest, context); return;
            case "swap": doSwap(rest, context); return;
            case "bury": doBury(rest, context, true); return;
            case "unbury": doBury(rest, context, false); return;
            case "mute": doMute(rest, context, true); return;
            case "unmute": doMute(rest, context, false); return;
            case "gag": doGag(rest, context, true); return;
            case "ungag": doGag(rest, context, false); return;
            case "silence": doMute(rest, context, true); doGag(rest, context, true); return;
            case "unsilence": doMute(rest, context, false); doGag(rest, context, false); return;
            case "color": doColor(rest, context); return;
            case "hide": doVisibility(rest, context, true); return;
            case "show": doVisibility(rest, context, false); return;
            case "scale": doScale(rest, context); return;
            case "fire": case "accept": doAcceptInput(rest, context); return;
            case "explode": doExplode(rest, context); return;
            case "shake": doShake(rest, context); return;
            case "fade": doFade(rest, context); return;
            case "precache": doPrecache(rest, context); return;
            case "grant": doGrant(rest, context); return;
            case "revoke": doRevoke(rest, context); return;
            case "terminate": doTerminateRound(rest, context); return;
            case "pause": Server.ExecuteCommand("mp_pause_match"); return;
            case "unpause": Server.ExecuteCommand("mp_unpause_match"); return;
            case "parent": doParent(rest, context); return;
            case "unparent": doUnparent(rest, context); return;
            case "take": doTake(rest, context); return;
            case "defuse": doDefuse(rest, context); return;
            case "load":
                if (rest.Trim().ToLower().StartsWith("gamedata")) doLoadGamedata(rest.Trim().Substring(8), context);
                return;
            case "write":
                doWriteMem(rest, context);
                return;
            case "save":
                if (rest.Trim().ToLower().StartsWith("json ")) doSaveJson(rest.Trim().Substring(5), context);
                else saveVariables();
                return;
            case "reload": reloadAll(); return;
            case "print":
            case "log":
                Console.WriteLine($"CSkript {evalStr(rest, context)}");
                return;
            default:
                Console.WriteLine($"CSkript unknown statement '{verb}'");
                return;
        }
    }

    private void doCall(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        if (body.ToLower().StartsWith("event "))
        {
            string evBody = body.Substring("event ".Length);
            var (evExpr, evArgsPart) = SplitFirst(evBody, " with ");
            string evName = evalStr(evExpr, context).ToLower();
            if (!customEventTriggers.TryGetValue(evName, out var list))
                return;
            var evArgs = new List<object?>();
            if (evArgsPart != null)
                foreach (var chunk in SplitCommas(evArgsPart))
                    evArgs.Add(eval(chunk.Trim(), context));
            foreach (var trigger in list)
            {
                var ctx = new ScriptContext { Player = context.Player, Depth = context.Depth + 1 };
                ctx.Binds["player"] = context.Player;
                for (int i = 0; i < evArgs.Count; i++)
                    ctx.Binds[$"arg {i + 1}"] = evArgs[i];
                ctx.Binds["arg-count"] = (double)evArgs.Count;
                runTrigger(trigger, ctx);
            }
            return;
        }

        var (fnExpr, argPart) = SplitFirst(body, " with ");
        string name = evalStr(fnExpr, context);
        var args = new List<object?>();
        if (argPart != null)
            foreach (var chunk in SplitCommas(argPart))
                args.Add(eval(chunk.Trim(), context));
        invokeFunction(name, args, context);
    }

    private void doSet(string rest, ScriptContext context)
    {
        string lowRest = rest.Trim().ToLower();

        if (lowRest.StartsWith("schema "))
        {
            string body = rest.Trim().Substring("schema ".Length);
            int sp = body.IndexOf(' ');
            if (sp < 0) throw new Exception("bad set schema syntax");
            string kind = body.Substring(0, sp).Trim();
            body = body.Substring(sp + 1).Trim();
            if (body.ToLower().StartsWith("of ")) body = body.Substring(3).Trim();
            var (entExpr, afterEnt) = SplitFirst(body, " class ");
            if (afterEnt == null) throw new Exception("missing 'class' in set schema");
            var (clsExpr, afterCls) = SplitFirst(afterEnt, " field ");
            if (afterCls == null) throw new Exception("missing 'field' in set schema");
            var (fldExpr, valExpr) = SplitFirst(afterCls, " to ");
            if (valExpr == null) throw new Exception("missing 'to' in set schema");
            setSchemaField(eval(entExpr, context), kind, evalStr(clsExpr, context), evalStr(fldExpr, context), eval(valExpr, context));
            return;
        }

        if (lowRest.StartsWith("t score to "))
        {
            setTeamScore(2, ToInt(eval(rest.Trim().Substring("t score to ".Length), context)));
            return;
        }

        if (lowRest.StartsWith("ct score to "))
        {
            setTeamScore(3, ToInt(eval(rest.Trim().Substring("ct score to ".Length), context)));
            return;
        }

        if (lowRest.StartsWith("fake convar "))
        {
            string body = rest.Trim().Substring("fake convar ".Length);
            var (cvExpr, afterCv) = SplitFirst(body, " to ");
            if (afterCv == null) throw new Exception("usage: set fake convar \"<name>\" to <val> for <player>");
            var (valExpr, forExpr) = SplitFirst(afterCv, " for ");
            if (forExpr == null) throw new Exception("usage: set fake convar \"<name>\" to <val> for <player>");
            if (toController(eval(forExpr, context)) is CCSPlayerController p && p.IsValid)
                p.SetFakeClientConVar(evalStr(cvExpr, context), evalStr(valExpr, context));
            return;
        }

        if (lowRest.StartsWith("glow viewer "))
        {
            string body = rest.Trim().Substring("glow viewer ".Length);
            if (body.ToLower().StartsWith("of ")) body = body.Substring(3).Trim();
            else if (body.ToLower().StartsWith("for ")) body = body.Substring(4).Trim();
            var (whoExpr, valExpr) = SplitFirst(body, " to ");
            if (valExpr == null) throw new Exception("usage: set glow viewer <player> to <bool>");
            if (toController(eval(whoExpr, context)) is CCSPlayerController p && p.IsValid)
                setGlobalGlowViewer(p, Bool(eval(valExpr, context)));
            return;
        }

        if (lowRest.StartsWith("cooldown "))
        {
            string body = rest.Trim().Substring("cooldown ".Length);
            var (headPart, durPart) = SplitFirst(body, " to ");
            if (durPart == null) throw new Exception("usage: set cooldown \"<name>\" [of <player>] to <duration>");
            var (nameExpr, targetExpr) = SplitFirst(headPart, " of ");
            if (targetExpr == null) (nameExpr, targetExpr) = SplitFirst(headPart, " for ");
            object? target = targetExpr != null ? eval(targetExpr, context) : null;
            setCooldown(evalStr(nameExpr, context), target, parseDuration(expand(durPart.Trim(), context)));
            return;
        }

        if (lowRest.StartsWith("killfeed icon "))
        {
            string body = rest.Trim().Substring("killfeed icon ".Length);
            if (body.ToLower().StartsWith("of ")) body = body.Substring(3).Trim();
            else if (body.ToLower().StartsWith("for ")) body = body.Substring(4).Trim();
            var (whoExpr, wpnExpr) = SplitFirst(body, " to ");
            if (wpnExpr == null) throw new Exception("usage: set killfeed icon of <player> to \"<weapon>\"");
            var p = toController(eval(whoExpr, context));
            if (p != null && p.IsValid && p.UserId.HasValue)
                PendingFakeKills[p.UserId.Value] = (evalStr(wpnExpr, context), false);
            return;
        }

        if (lowRest.StartsWith("convar "))
        {
            string body = rest.Trim().Substring("convar ".Length);
            var (cvExpr, valExpr) = SplitFirst(body, " to ");
            if (valExpr == null) throw new Exception("usage: set convar \"<name>\" to <val>");
            setConVarVal(evalStr(cvExpr, context), eval(valExpr, context));
            return;
        }

        if (lowRest.StartsWith("immunity of "))
        {
            string body = rest.Trim().Substring("immunity of ".Length);
            var (who, valExpr) = SplitFirst(body, " to ");
            if (valExpr == null) throw new Exception("usage: set immunity of <player> to <n>");
            if (toController(eval(who, context)) is CCSPlayerController p && p.IsValid)
                AdminManager.SetPlayerImmunity(p, (uint)Math.Max(0, ToInt(eval(valExpr, context))));
            return;
        }

        if (lowRest.StartsWith("model of "))
        {
            string body = rest.Trim().Substring("model of ".Length);
            var (who, valExpr) = SplitFirst(body, " to ");
            if (valExpr == null) throw new Exception("usage: set model of <entity> to \"<path>\"");
            var m = toModelEntity(eval(who, context));
            if (m != null && m.IsValid) m.SetModel(evalStr(valExpr, context));
            return;
        }

        if (lowRest.StartsWith("listen override of "))
        {
            string body = rest.Trim().Substring("listen override of ".Length);
            var (p1Expr, afterP1) = SplitFirst(body, " to ");
            if (afterP1 == null) throw new Exception("usage: set listen override of <p1> to <p2> as default|mute|hear");
            var (p2Expr, modeExpr) = SplitFirst(afterP1, " as ");
            if (modeExpr == null) throw new Exception("usage: set listen override of <p1> to <p2> as default|mute|hear");
            var p1 = toController(eval(p1Expr, context));
            var p2 = toController(eval(p2Expr, context));
            if (p1 != null && p1.IsValid && p2 != null && p2.IsValid)
            {
                var ov = evalStr(modeExpr, context).ToLower() switch
                {
                    "mute" => ListenOverride.Mute,
                    "hear" => ListenOverride.Hear,
                    _ => ListenOverride.Default
                };
                p1.SetListenOverride(p2, ov);
            }
            return;
        }

        var (lhs, rhs) = SplitFirst(rest, " to ");
        if (rhs == null)
            throw new Exception("usage: set <target> to <value>");

        lhs = lhs.Trim();
        string low = lhs.ToLower();

        if (low.StartsWith("pending fake kill for "))
        {
            setPendingFakeKill(lhs.Substring("pending fake kill for ".Length).Trim(), rhs, context);
            return;
        }

        if (low == "event-weapon")
        {
            if (context.Death != null)
                context.Death.Weapon = Str(eval(rhs, context));
            return;
        }

        if (low == "event-attacker-in-air")
        {
            if (context.Death != null)
                try { context.Death.Attackerinair = Bool(eval(rhs, context)); } catch { }
            return;
        }

        if (low == "damage")
        {
            if (context.DamageInfo != null)
                context.DamageInfo.Damage = (float)evalNum(rhs, context);
            return;
        }

        if (low.StartsWith("key "))
        {
            var (kExpr, ofPart) = SplitFirst(lhs.Substring(4), " of ");
            if (ofPart != null)
            {
                object? col = eval(ofPart.Trim(), context);
                object? k = eval(kExpr.Trim(), context);
                object? v = eval(rhs, context);
                if (col is Dictionary<string, object?> d) d[Str(k)] = v;
                else if (col is List<object?> l)
                {
                    int idx = ToInt(k);
                    while (l.Count <= idx) l.Add(null);
                    if (idx >= 0) l[idx] = v;
                }
                return;
            }
        }

        int apos = FindPossessive(lhs);
        if (apos >= 0)
        {
            string who = lhs.Substring(0, apos).Trim();
            string prop = lhs.Substring(apos + 2).Trim();
            setProperty(eval(who, context), prop.ToLower(), eval(rhs, context), context);
            return;
        }

        if (lhs.StartsWith("{"))
        {
            setVar(varKey(lhs, context), eval(rhs, context), context);
            return;
        }

        throw new Exception($"cannot assign to '{lhs}'");
    }

    private void doDelete(string rest, ScriptContext context)
    {
        string arg = rest.Trim();

        if (arg.ToLower().StartsWith("cooldown "))
        {
            string body = arg.Substring("cooldown ".Length);
            var (nameExpr, targetExpr) = SplitFirst(body, " of ");
            if (targetExpr == null) (nameExpr, targetExpr) = SplitFirst(body, " for ");
            object? target = targetExpr != null ? eval(targetExpr, context) : null;
            deleteCooldown(evalStr(nameExpr, context), target);
            return;
        }

        if (arg.ToLower().StartsWith("pending fake kill for "))
        {
            int uid = ToInt(eval(arg.Substring("pending fake kill for ".Length).Trim(), context));
            PendingFakeKills.Remove(uid);
            return;
        }

        if (!arg.StartsWith("{"))
        {
            object? obj = eval(arg, context);
            if (obj is List<object?> dl) { dl.Clear(); return; }
            if (obj is Dictionary<string, object?> dm) { dm.Clear(); return; }
            throw new Exception("usage: delete {var}");
        }
        object? existingDel = getVar(varKey(arg, context), context);
        if (existingDel is List<object?> dl2) { dl2.Clear(); return; }
        if (existingDel is Dictionary<string, object?> dm2) { dm2.Clear(); return; }
        removeVar(varKey(arg, context), context);
    }

    private void doClear(string rest, ScriptContext context)
    {
        string arg = rest.Trim();
        string low = arg.ToLower();
        if (low == "all visibility")
        {
            clearAllVisibility();
            return;
        }
        if (low.StartsWith("visibility of "))
        {
            clearVisibilityOf(eval(arg.Substring("visibility of ".Length).Trim(), context));
            return;
        }
        if (low.StartsWith("menu "))
        {
            string mname = evalStr(arg.Substring("menu ".Length).Trim(), context);
            if (menuDefs.TryGetValue(mname, out var def))
                def.Options.Clear();
            return;
        }
        if (!arg.StartsWith("{"))
            throw new Exception("usage: clear {list::*} | clear visibility of <entity> | clear menu \"<name>\"");
        removeVar(varKey(arg, context), context);
    }

    private void doAdd(string rest, ScriptContext context)
    {
        string trimmed = rest.Trim();
        if (trimmed.ToLower().StartsWith("option "))
        {
            string body = trimmed.Substring("option ".Length);
            var (labelExpr, afterLabel) = SplitFirst(body, " to menu ");
            if (afterLabel == null)
                throw new Exception("usage: add option \"<label>\" to menu \"<name>\" running \"<func>\" [with <args>]");
            var (menuExpr, runPart) = SplitFirst(afterLabel, " running ");
            if (runPart == null)
                throw new Exception("usage: add option \"<label>\" to menu \"<name>\" running \"<func>\" [with <args>]");
            var (fnExpr, withPart) = SplitFirst(runPart, " with ");
            string mname = evalStr(menuExpr, context);
            if (!menuDefs.TryGetValue(mname, out var def))
            {
                def = new MenuDef { Name = mname, Title = mname, Source = context.Source };
                menuDefs[mname] = def;
            }
            var args = new List<object?>();
            if (withPart != null)
                foreach (var chunk in SplitCommas(withPart))
                    args.Add(eval(chunk.Trim(), context));
            def.Options.Add(new MenuOption
            {
                Display = evalStr(labelExpr, context),
                CallbackFunc = evalStr(fnExpr, context),
                CallbackArgs = args
            });
            return;
        }

        var (val, dest) = SplitFirst(rest, " to ");
        if (dest == null)
            throw new Exception("usage: add <value> to {var}|{list::*} | add <player> to group \"<group>\"");

        string destTrim = dest.Trim();
        if (destTrim.ToLower().StartsWith("group "))
        {
            string grp = evalStr(destTrim.Substring("group ".Length).Trim(), context);
            if (toController(eval(val, context)) is CCSPlayerController p && p.IsValid)
                AdminManager.AddPlayerToGroup(p, grp);
            return;
        }

        object? destVal = eval(destTrim, context);
        if (destVal is List<object?> dynList)
        {
            dynList.Add(eval(val, context));
            return;
        }

        if (!destTrim.StartsWith("{"))
            throw new Exception("usage: add <value> to {var}|{list::*}");

        string key = varKey(destTrim, context);
        var store = storeFor(key, context);

        if (!key.EndsWith("::*"))
        {
            double cur = store.TryGetValue(key, out var existing) ? Num(existing) : 0;
            store[key] = cur + evalNum(val, context);
            markDirty(key);
            return;
        }

        string prefix = key.Substring(0, key.Length - 1);
        int next = 1;
        foreach (var k in store.Keys)
        {
            if (!k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            string seg = k.Substring(prefix.Length);
            int cut = seg.IndexOf("::", StringComparison.Ordinal);
            if (cut >= 0) seg = seg.Substring(0, cut);
            if (int.TryParse(seg, out int num) && num >= next) next = num + 1;
        }

        store[prefix + next] = eval(val, context);
        markDirty(key);
    }

    private void doSubtract(string rest, ScriptContext context)
    {
        var (val, dest) = SplitFirst(rest, " from ");
        if (dest == null || !dest.Trim().StartsWith("{"))
            throw new Exception("usage: subtract <n> from {var}");
        string key = varKey(dest.Trim(), context);
        var store = storeFor(key, context);
        double cur = store.TryGetValue(key, out var existing) ? Num(existing) : 0;
        store[key] = cur - evalNum(val, context);
        markDirty(key);
    }

    private void doMultiply(string rest, ScriptContext context)
    {
        var (dest, val) = SplitFirst(rest, " by ");
        if (val == null || !dest.Trim().StartsWith("{"))
            throw new Exception("usage: multiply {var} by <n>");
        string key = varKey(dest.Trim(), context);
        var store = storeFor(key, context);
        double cur = store.TryGetValue(key, out var existing) ? Num(existing) : 0;
        store[key] = cur * evalNum(val, context);
        markDirty(key);
    }

    private void doDivide(string rest, ScriptContext context)
    {
        var (dest, val) = SplitFirst(rest, " by ");
        if (val == null || !dest.Trim().StartsWith("{"))
            throw new Exception("usage: divide {var} by <n>");
        double denom = evalNum(val, context);
        string key = varKey(dest.Trim(), context);
        var store = storeFor(key, context);
        double cur = store.TryGetValue(key, out var existing) ? Num(existing) : 0;
        store[key] = denom != 0 ? cur / denom : 0;
        markDirty(key);
    }

    private void doSortList(string rest, ScriptContext context)
    {
        string arg = rest.Trim();
        bool desc = false;
        if (arg.EndsWith(" descending", StringComparison.OrdinalIgnoreCase))
        {
            desc = true;
            arg = arg.Substring(0, arg.Length - " descending".Length).Trim();
        }
        else if (arg.EndsWith(" desc", StringComparison.OrdinalIgnoreCase))
        {
            desc = true;
            arg = arg.Substring(0, arg.Length - " desc".Length).Trim();
        }
        if (!arg.StartsWith("{")) throw new Exception("usage: sort {list::*} [descending]");
        string key = varKey(arg, context);
        if (!key.EndsWith("::*")) return;
        string prefix = key.Substring(0, key.Length - 1);
        var store = storeFor(key, context);
        var entries = new ListView(store, prefix).Entries().Select(e => e.value).ToList();
        entries.Sort((a, b) =>
        {
            int cmp = (a is double da && b is double db)
                ? da.CompareTo(db)
                : string.Compare(Str(a), Str(b), StringComparison.OrdinalIgnoreCase);
            return desc ? -cmp : cmp;
        });
        removeVar(key, context);
        for (int i = 0; i < entries.Count; i++)
            store[prefix + (i + 1)] = entries[i];
        markDirty(key);
    }

    private void doReverseList(string rest, ScriptContext context)
    {
        string arg = rest.Trim();
        if (!arg.StartsWith("{")) throw new Exception("usage: reverse {list::*}");
        string key = varKey(arg, context);
        if (!key.EndsWith("::*")) return;
        string prefix = key.Substring(0, key.Length - 1);
        var store = storeFor(key, context);
        var entries = new ListView(store, prefix).Entries().Select(e => e.value).ToList();
        entries.Reverse();
        removeVar(key, context);
        for (int i = 0; i < entries.Count; i++)
            store[prefix + (i + 1)] = entries[i];
        markDirty(key);
    }

    private void doSplit(string rest, ScriptContext context)
    {
        var (srcExpr, afterSrc) = SplitFirst(rest, " by ");
        if (afterSrc == null) throw new Exception("usage: split <string> by <sep> into {list::*}");
        var (sepExpr, destExpr) = SplitFirst(afterSrc, " into ");
        if (destExpr == null || !destExpr.Trim().StartsWith("{"))
            throw new Exception("usage: split <string> by <sep> into {list::*}");
        string src = evalStr(srcExpr, context);
        string sep = evalStr(sepExpr, context);
        string key = varKey(destExpr.Trim(), context);
        if (!key.EndsWith("::*")) return;
        removeVar(key, context);
        string prefix = key.Substring(0, key.Length - 1);
        var store = storeFor(key, context);
        var parts = sep.Length == 0 ? src.Select(c => c.ToString()).ToArray() : src.Split(sep);
        for (int i = 0; i < parts.Length; i++)
            store[prefix + (i + 1)] = parts[i];
        markDirty(key);
    }

    private void doCreate(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        if (!body.ToLower().StartsWith("menu "))
            throw new Exception("usage: create menu \"<name>\" titled \"<title>\"");
        body = body.Substring("menu ".Length).Trim();
        var (nameExpr, titleExpr) = SplitFirst(body, " titled ");
        string name = evalStr(nameExpr, context);
        string title = titleExpr != null ? evalStr(titleExpr, context) : name;
        menuDefs[name] = new MenuDef { Name = name, Title = title, Source = context.Source };
    }

    private void doGlow(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        string? scopeText = null;
        CCSPlayerController? viewer = null;
        int range = 5000;

        var (beforeFor, forPart) = SplitFirst(body, " for ");
        if (forPart != null)
        {
            body = beforeFor;
            string lowFor = forPart.Trim().ToLower();
            if (lowFor is "all" or "everyone" or "enemies" or "enemy" or "teammates" or "team" or "allies")
                scopeText = lowFor;
            else
                viewer = toController(eval(forPart, context));
        }

        var (beforeRange, rangePart) = SplitFirst(body, " range ");
        if (rangePart != null)
        {
            body = beforeRange;
            range = ToInt(eval(rangePart, context));
        }

        var (whoExpr, colorPart) = SplitFirst(body, " color ");
        int r = 255, g = 255, b = 255;
        if (colorPart != null)
        {
            var rgb = SplitTokens(colorPart);
            if (rgb.Count >= 3)
            {
                r = Math.Clamp(ToInt(eval(rgb[0], context)), 0, 255);
                g = Math.Clamp(ToInt(eval(rgb[1], context)), 0, 255);
                b = Math.Clamp(ToInt(eval(rgb[2], context)), 0, 255);
            }
        }
        else
        {
            whoExpr = body;
        }

        if (toController(eval(whoExpr, context)) is CCSPlayerController target && target.IsValid)
            setEntityGlow(target, r, g, b, range, scopeText, viewer);
    }

    private void doUnglow(string rest, ScriptContext context)
    {
        string arg = rest.Trim();
        if (arg.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            clearAllGlows();
            return;
        }
        if (toController(eval(arg, context)) is CCSPlayerController target && target.IsValid)
            removeEntityGlow(target);
    }

    private void doShuffleList(string rest, ScriptContext context)
    {
        string arg = rest.Trim();
        if (!arg.StartsWith("{")) throw new Exception("usage: shuffle {list::*}");
        string key = varKey(arg, context);
        if (!key.EndsWith("::*")) return;
        string prefix = key.Substring(0, key.Length - 1);
        var store = storeFor(key, context);
        var entries = new ListView(store, prefix).Entries().Select(e => e.value).ToList();
        for (int i = entries.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (entries[i], entries[j]) = (entries[j], entries[i]);
        }
        removeVar(key, context);
        for (int i = 0; i < entries.Count; i++)
            store[prefix + (i + 1)] = entries[i];
        markDirty(key);
    }

    private void doRegister(string rest, ScriptContext context)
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

            entry.Fields[field] = eval(valExpr, context);
        }

        entry.Handle = entry.Fields.TryGetValue("handle", out var h) ? ToHandle(h) : nint.Zero;
        registryRegister(name, entry);
    }

    private void doUnregister(string rest, ScriptContext context)
    {
        var (phrase, handleExpr) = SplitFirst(rest, " with handle ");
        if (handleExpr == null)
            throw new Exception("usage: unregister <name> with handle <h>");

        registryRemove(Singularize(phrase.Trim()), ToHandle(eval(handleExpr, context)));
    }

    private void setPendingFakeKill(string userExpr, string rhs, ScriptContext context)
    {
        int uid = ToInt(eval(userExpr, context));
        string value = rhs.Trim();
        if (value.ToLower().StartsWith("weapon "))
            value = value.Substring("weapon ".Length).Trim();

        var (wpnExpr, airExpr) = SplitFirst(value, " and in air ");
        string weapon = Str(eval(wpnExpr, context));
        bool inAir = airExpr != null && Bool(eval(airExpr, context));
        PendingFakeKills[uid] = (weapon, inAir);
    }

    private void doTeleport(string rest, ScriptContext context)
    {
        var (who, tail) = SplitFirst(rest, " to ");
        if (tail == null)
            throw new Exception("usage: teleport <entity> to <pos> [with angles <ang> and velocity <vel>]");

        string posExpr = tail;
        string? angExpr = null;
        string? velExpr = null;

        var (posPart, afterPos) = SplitFirst(tail, " with angles ");
        if (afterPos != null)
        {
            posExpr = posPart;
            var (ang, vel) = SplitFirst(afterPos, " and velocity ");
            angExpr = ang;
            velExpr = vel;
        }
        else
        {
            var (posPart2, velPart2) = SplitFirst(tail, " with velocity ");
            if (velPart2 != null)
            {
                posExpr = posPart2;
                velExpr = velPart2;
            }
        }

        var target = eval(who, context);
        VectorCS? pos = toTeleportVector(posExpr, context);
        QAngle? angle = toTeleportAngle(angExpr, context);
        VectorCS? velo = toTeleportVector(velExpr, context);

        var ent = toEntity(target);
        if (ent != null && ent.IsValid)
            ent.Teleport(pos, angle, velo);
    }

    private void doDeal(string rest, ScriptContext context)
    {
        const string head = "schema take damage ";
        string body = rest.Trim();
        if (body.ToLower().StartsWith(head))
            body = body.Substring(head.Length);
        else if (body.ToLower().StartsWith("damage "))
            body = body.Substring("damage ".Length);
        else
            throw new Exception("usage: deal [schema take] damage <n> from <a> to <b>");

        var (amt, afterAmt) = SplitFirst(body, " from ");
        if (afterAmt == null)
            throw new Exception("usage: deal [schema take] damage <n> from <a> to <b>");
        var (fromExpr, toExpr) = SplitFirst(afterAmt, " to ");
        if (toExpr == null)
            throw new Exception("usage: deal [schema take] damage <n> from <a> to <b>");

        int dmg = (int)Math.Round(evalNum(amt, context));
        var attacker = toController(eval(fromExpr, context));
        var victim = toController(eval(toExpr, context));
        if (victim != null)
            TakeFakeDamage(attacker, victim, dmg);
    }

    private void doDrop(string rest, ScriptContext context)
    {
        string arg = rest.Trim();
        if (arg.ToLower().StartsWith("all weapons of "))
        {
            var pAll = toController(eval(arg.Substring("all weapons of ".Length).Trim(), context));
            var weapons = pAll?.PlayerPawn?.Value?.WeaponServices?.MyWeapons;
            if (pAll != null && pAll.IsValid && weapons != null)
            {
                foreach (var h in weapons.ToList())
                {
                    var w = h.Value;
                    if (w != null && w.IsValid && !w.DesignerName.Contains("knife") && !w.DesignerName.Contains("c4"))
                    {
                        pAll.ExecuteClientCommand($"use {w.DesignerName}");
                        pAll.DropActiveWeapon();
                    }
                }
            }
            return;
        }

        const string tail = "'s active weapon";
        if (arg.ToLower().EndsWith(tail))
            arg = arg.Substring(0, arg.Length - tail.Length).Trim();

        if (toController(eval(arg, context)) is CCSPlayerController p && p.IsValid)
            p.DropActiveWeapon();
    }

    private void doCommit(string rest, ScriptContext context)
    {
        string arg = rest.Trim();
        if (arg.ToLower().StartsWith("suicide "))
            arg = arg.Substring("suicide ".Length).Trim();
        else if (arg.ToLower() == "suicide")
            arg = "player";

        if (toController(eval(arg, context)) is CCSPlayerController p && p.IsValid)
            p.CommitSuicide(true, true);
    }

    private void doKill(string rest, ScriptContext context)
    {
        if (toController(eval(rest.Trim(), context)) is CCSPlayerController p && p.IsValid)
            p.CommitSuicide(true, true);
    }

    private void doRespawn(string rest, ScriptContext context)
    {
        if (toController(eval(rest.Trim(), context)) is CCSPlayerController p && p.IsValid)
            p.Respawn();
    }

    private void doKick(string rest, ScriptContext context)
    {
        if (toController(eval(rest.Trim(), context)) is CCSPlayerController p && p.IsValid && p.UserId.HasValue)
            Server.ExecuteCommand($"kickid {p.UserId.Value}");
    }

    private void doBan(string rest, ScriptContext context)
    {
        var (who, durPart) = SplitFirst(rest, " for ");
        double mins = 0;
        if (durPart != null) mins = parseDuration(durPart.Trim()) / 60.0;
        if (toController(eval(who, context)) is CCSPlayerController p && p.IsValid && p.UserId.HasValue)
            Server.ExecuteCommand($"banid {(int)Math.Round(mins)} {p.UserId.Value} kick");
    }

    private void doDisconnect(string rest, ScriptContext context)
    {
        if (toController(eval(rest.Trim(), context)) is CCSPlayerController p && p.IsValid)
            p.Disconnect(NetworkDisconnectionReason.NETWORK_DISCONNECT_KICKED);
    }

    private void doStrip(string rest, ScriptContext context)
    {
        string arg = rest.Trim();
        if (arg.ToLower().StartsWith("weapons from "))
            arg = arg.Substring("weapons from ".Length).Trim();
        else if (arg.ToLower().StartsWith("from "))
            arg = arg.Substring("from ".Length).Trim();

        if (toController(eval(arg, context)) is not CCSPlayerController p || !p.IsValid)
            return;

        p.RemoveWeapons();
    }

    private void doSwitch(string rest, ScriptContext context)
    {
        var (who, teamExpr) = SplitFirst(rest, " to team ");
        if (teamExpr == null)
            throw new Exception("usage: switch <player> to team <n>");

        if (toController(eval(who, context)) is CCSPlayerController p && p.IsValid)
            p.SwitchTeam((CsTeam)ToInt(eval(teamExpr, context)));
    }

    private void doChange(string rest, ScriptContext context)
    {
        string low = rest.Trim().ToLower();
        if (low.StartsWith("map to "))
        {
            string map = evalStr(rest.Trim().Substring("map to ".Length).Trim(), context);
            Server.ExecuteCommand($"changelevel {map}");
            return;
        }
        if (low.StartsWith("team of "))
        {
            string body = rest.Trim().Substring("team of ".Length);
            var (who, teamExpr) = SplitFirst(body, " to ");
            if (teamExpr == null) throw new Exception("usage: change team of <player> to <n>");
            if (toController(eval(who, context)) is CCSPlayerController p && p.IsValid)
                p.ChangeTeam((CsTeam)ToInt(eval(teamExpr, context)));
            return;
        }
        throw new Exception("usage: change map to \"<map>\" | change team of <player> to <n>");
    }

    private void doRemove(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        string low = body.ToLower();

        if (low.StartsWith("weapon "))
        {
            var (wExpr, fromExpr) = SplitFirst(body.Substring("weapon ".Length), " from ");
            if (fromExpr == null) throw new Exception("usage: remove weapon \"<name>\" from <player>");
            string targetName = evalStr(wExpr, context);
            var p = toController(eval(fromExpr, context));
            var guns = p?.PlayerPawn?.Value?.WeaponServices?.MyWeapons;
            if (guns != null)
            {
                foreach (var h in guns.ToList())
                {
                    var w = h.Value;
                    if (w != null && w.IsValid && w.DesignerName.Contains(targetName, StringComparison.OrdinalIgnoreCase))
                        w.Remove();
                }
            }
            return;
        }

        var (valPart, fromPart) = SplitFirst(body, " from ");
        if (fromPart != null)
        {
            string ft = fromPart.Trim();
            if (ft.ToLower().StartsWith("group "))
            {
                string grp = evalStr(ft.Substring("group ".Length).Trim(), context);
                if (toController(eval(valPart, context)) is CCSPlayerController p && p.IsValid)
                    AdminManager.RemovePlayerFromGroup(p, true, grp);
                return;
            }
            object? fromVal = eval(ft, context);
            if (fromVal is List<object?> dl)
            {
                object? needle = eval(valPart, context);
                int idx = dl.FindIndex(x => equalValues(x, needle));
                if (idx >= 0) dl.RemoveAt(idx);
                return;
            }
            if (fromVal is Dictionary<string, object?> dm)
            {
                dm.Remove(Str(eval(valPart, context)));
                return;
            }
            if (ft.StartsWith("{"))
            {
                string key = varKey(ft, context);
                if (key.EndsWith("::*"))
                {
                    string prefix = key.Substring(0, key.Length - 1);
                    var store = storeFor(key, context);
                    object? needle = eval(valPart, context);
                    var toDel = store.Where(kv => kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && string.Equals(Str(kv.Value), Str(needle), StringComparison.OrdinalIgnoreCase))
                        .Select(kv => kv.Key).ToList();
                    foreach (var k in toDel) store.Remove(k);
                    markDirty(key);
                }
                return;
            }
        }

        var ent = toEntity(eval(body, context));
        if (ent != null && ent.IsValid)
            ent.Remove();
    }

    private void doGive(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        string low = body.ToLower();

        if (low.StartsWith("money "))
        {
            var (amtExpr, toP) = SplitFirst(body.Substring("money ".Length), " to ");
            if (toP == null) throw new Exception("usage: give money <n> to <player>");
            var p = toController(eval(toP, context));
            if (p?.InGameMoneyServices != null && p.IsValid)
            {
                p.InGameMoneyServices.Account += ToInt(eval(amtExpr, context));
                notifyChange(p, "CCSPlayerController", "m_pInGameMoneyServices");
            }
            return;
        }

        if (low.StartsWith("armor "))
        {
            var (amtExpr, toP) = SplitFirst(body.Substring("armor ".Length), " to ");
            if (toP == null) throw new Exception("usage: give armor <n> to <player>");
            var pw = toPawn(eval(toP, context));
            if (pw != null && pw.IsValid)
            {
                pw.ArmorValue += ToInt(eval(amtExpr, context));
                notifyChange(pw, "CCSPlayerPawn", "m_ArmorValue");
            }
            return;
        }

        const string head = "named item ";
        if (low.StartsWith(head))
            body = body.Substring(head.Length);

        var (itemExpr, toExpr) = SplitFirst(body, " to ");
        if (toExpr == null)
            throw new Exception("usage: give [named item] \"<item>\" to <player>");

        string item = Str(eval(itemExpr, context));
        if (toController(eval(toExpr, context)) is CCSPlayerController player && player.IsValid)
            player.GiveNamedItem(item);
    }

    private void doTake(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        if (body.ToLower().StartsWith("money "))
        {
            var (amtExpr, fromP) = SplitFirst(body.Substring("money ".Length), " from ");
            if (fromP == null) throw new Exception("usage: take money <n> from <player>");
            var p = toController(eval(fromP, context));
            if (p?.InGameMoneyServices != null && p.IsValid)
            {
                p.InGameMoneyServices.Account = Math.Max(0, p.InGameMoneyServices.Account - ToInt(eval(amtExpr, context)));
                notifyChange(p, "CCSPlayerController", "m_pInGameMoneyServices");
            }
            return;
        }
        throw new Exception("usage: take money <n> from <player>");
    }

    private void doParent(string rest, ScriptContext context)
    {
        var (childExpr, targetExpr) = SplitFirst(rest, " to ");
        if (targetExpr == null) throw new Exception("usage: parent <entity> to <target>");
        var child = toEntity(eval(childExpr, context));
        var target = toEntity(eval(targetExpr, context));
        if (child != null && child.IsValid && target != null && target.IsValid)
            child.AcceptInput("SetParent", target, null, "!activator", 0);
    }

    private void doUnparent(string rest, ScriptContext context)
    {
        var child = toEntity(eval(rest.Trim(), context));
        if (child != null && child.IsValid)
            child.AcceptInput("ClearParent", null, null, "", 0);
    }

    private void doDefuse(string rest, ScriptContext context)
    {
        var c4 = Utilities.FindAllEntitiesByDesignerName<CPlantedC4>("planted_c4").FirstOrDefault();
        if (c4 != null && c4.IsValid && !c4.BombDefused && !c4.HasExploded)
        {
            c4.BombDefused = true;
            notifyChange(c4, "CPlantedC4", "m_bBombDefused");
        }
    }

    private void doEquip(string rest, ScriptContext context)
    {
        var (itemExpr, forExpr) = SplitFirst(rest, " for ");
        if (forExpr == null) throw new Exception("usage: equip \"<weapon>\" for <player>");
        if (toController(eval(forExpr, context)) is CCSPlayerController p && p.IsValid)
            p.ExecuteClientCommand($"use {evalStr(itemExpr, context)}");
    }

    private void doRefill(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        if (body.ToLower().StartsWith("ammo of "))
            body = body.Substring("ammo of ".Length).Trim();
        else if (body.ToLower().StartsWith("ammo "))
            body = body.Substring("ammo ".Length).Trim();

        object? target = eval(body, context);
        if (toController(target) is CCSPlayerController p && p.IsValid)
        {
            var guns = p.PlayerPawn?.Value?.WeaponServices?.MyWeapons;
            if (guns == null) return;
            foreach (var h in guns)
            {
                var w = h.Value;
                if (w == null || !w.IsValid) continue;
                refillWeapon(w);
            }
            return;
        }
        var single = toWeapon(target);
        if (single != null && single.IsValid)
            refillWeapon(single);
    }

    private void refillWeapon(CBasePlayerWeapon w)
    {
        var vdata = w.VData?.As<CCSWeaponBaseVData>();
        if (vdata != null)
        {
            w.Clip1 = vdata.MaxClip1;
            w.ReserveAmmo[0] = vdata.PrimaryReserveAmmoMax;
            notifyChange(w, "CBasePlayerWeapon", "m_iClip1");
            notifyChange(w, "CBasePlayerWeapon", "m_pReserveAmmo");
        }
    }

    private void doFreeze(string rest, ScriptContext context, bool frozen)
    {
        if (toController(eval(rest.Trim(), context)) is CCSPlayerController p && p.IsValid)
            setPlayerFrozen(p, frozen);
    }

    private void doNoclip(string rest, ScriptContext context, bool enabled)
    {
        if (toController(eval(rest.Trim(), context)) is CCSPlayerController p && p.IsValid)
            setPlayerNoclip(p, enabled);
    }

    private void doBlind(string rest, ScriptContext context)
    {
        var (who, durPart) = SplitFirst(rest, " for ");
        double secs = durPart != null ? parseDuration(durPart.Trim()) : 3.0;
        var pw = toPawn(eval(who, context));
        if (pw != null && pw.IsValid)
        {
            pw.FlashDuration = (float)secs;
            pw.FlashMaxAlpha = 255f;
            notifyChange(pw, "CCSPlayerPawnBase", "m_flFlashDuration");
            notifyChange(pw, "CCSPlayerPawnBase", "m_flFlashMaxAlpha");
        }
    }

    private void doUnblind(string rest, ScriptContext context)
    {
        var pw = toPawn(eval(rest.Trim(), context));
        if (pw != null && pw.IsValid)
        {
            pw.FlashDuration = 0f;
            notifyChange(pw, "CCSPlayerPawnBase", "m_flFlashDuration");
        }
    }

    private void doSlap(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        double force = 300;
        int dmg = 0;

        var (beforeForce, forcePart) = SplitFirst(body, " with force ");
        if (forcePart != null)
        {
            body = beforeForce;
            force = evalNum(forcePart, context);
        }

        var (whoExpr, dmgPart) = SplitFirst(body, " for ");
        if (dmgPart != null)
        {
            body = whoExpr;
            string d = dmgPart.Trim();
            if (d.ToLower().EndsWith(" damage")) d = d.Substring(0, d.Length - " damage".Length).Trim();
            dmg = ToInt(eval(d, context));
        }

        var p = toController(eval(body, context));
        var pw = p?.PlayerPawn?.Value;
        if (p == null || !p.IsValid || pw == null || !pw.IsValid) return;

        float vx = (float)((rng.NextDouble() * 2 - 1) * force);
        float vy = (float)((rng.NextDouble() * 2 - 1) * force);
        float vz = (float)(force * 0.85);
        pw.Teleport(null, null, new VectorCS(vx, vy, vz));

        if (dmg > 0)
        {
            int newHealth = pw.Health - dmg;
            if (newHealth <= 0)
            {
                p.CommitSuicide(true, true);
            }
            else
            {
                pw.Health = newHealth;
                notifyChange(pw, "CBaseEntity", "m_iHealth");
            }
        }
    }

    private void doHeal(string rest, ScriptContext context)
    {
        var (who, amtExpr) = SplitFirst(rest, " by ");
        var p = toController(eval(who, context));
        var pw = p?.PlayerPawn?.Value;
        if (pw == null || !pw.IsValid) return;
        int max = pw.MaxHealth > 0 ? pw.MaxHealth : 100;
        pw.Health = amtExpr != null ? Math.Min(max, pw.Health + ToInt(eval(amtExpr, context))) : max;
        notifyChange(pw, "CBaseEntity", "m_iHealth");
    }

    private void doPush(string rest, ScriptContext context)
    {
        var (who, vecExpr) = SplitFirst(rest, " with ");
        if (vecExpr == null) throw new Exception("usage: push <player> with <vector>");
        var ent = toEntity(eval(who, context));
        if (ent == null || !ent.IsValid) return;
        Vector3 add = ToVec(eval(vecExpr, context));
        var cur = ent.AbsVelocity;
        float cx = cur != null ? cur.X : 0f;
        float cy = cur != null ? cur.Y : 0f;
        float cz = cur != null ? cur.Z : 0f;
        ent.Teleport(null, null, new VectorCS(cx + add.X, cy + add.Y, cz + add.Z));
    }

    private void doSwap(string rest, ScriptContext context)
    {
        var (aExpr, bExpr) = SplitFirst(rest, " and ");
        if (bExpr == null) throw new Exception("usage: swap <player1> and <player2>");
        var pa = toPawn(eval(aExpr, context));
        var pb = toPawn(eval(bExpr, context));
        if (pa == null || pb == null || !pa.IsValid || !pb.IsValid) return;
        if (pa.AbsOrigin == null || pb.AbsOrigin == null) return;

        var posA = new VectorCS(pa.AbsOrigin.X, pa.AbsOrigin.Y, pa.AbsOrigin.Z);
        var posB = new VectorCS(pb.AbsOrigin.X, pb.AbsOrigin.Y, pb.AbsOrigin.Z);
        QAngle? angA = pa.EyeAngles != null ? new QAngle(pa.EyeAngles.X, pa.EyeAngles.Y, pa.EyeAngles.Z) : null;
        QAngle? angB = pb.EyeAngles != null ? new QAngle(pb.EyeAngles.X, pb.EyeAngles.Y, pb.EyeAngles.Z) : null;
        VectorCS? velA = pa.AbsVelocity != null ? new VectorCS(pa.AbsVelocity.X, pa.AbsVelocity.Y, pa.AbsVelocity.Z) : null;
        VectorCS? velB = pb.AbsVelocity != null ? new VectorCS(pb.AbsVelocity.X, pb.AbsVelocity.Y, pb.AbsVelocity.Z) : null;

        pa.Teleport(posB, angB, velB);
        pb.Teleport(posA, angA, velA);
    }

    private void doBury(string rest, ScriptContext context, bool bury)
    {
        var (who, depthExpr) = SplitFirst(rest, " by ");
        float depth = depthExpr != null ? (float)evalNum(depthExpr, context) : 35f;
        var pw = toPawn(eval(who, context));
        if (pw == null || !pw.IsValid || pw.AbsOrigin == null) return;
        float dz = bury ? -depth : depth;
        pw.Teleport(new VectorCS(pw.AbsOrigin.X, pw.AbsOrigin.Y, pw.AbsOrigin.Z + dz), null, null);
    }

    private void doMute(string rest, ScriptContext context, bool mute)
    {
        if (toController(eval(rest.Trim(), context)) is CCSPlayerController p && p.IsValid)
            p.VoiceFlags = mute ? (p.VoiceFlags | VoiceFlags.Muted) : (p.VoiceFlags & ~VoiceFlags.Muted);
    }

    private void doGag(string rest, ScriptContext context, bool gag)
    {
        if (toController(eval(rest.Trim(), context)) is CCSPlayerController p && p.IsValid)
        {
            if (gag) gaggedPlayers.Add(p.SteamID);
            else gaggedPlayers.Remove(p.SteamID);
        }
    }

    private double evalDuration(string spec, ScriptContext context)
    {
        string raw = spec.Trim();
        string low = raw.ToLower();
        double mult = 1.0;
        string expr = raw;
        if (low.EndsWith(" milliseconds") || low.EndsWith(" millisecond"))
        {
            mult = 0.001;
            expr = raw.Substring(0, raw.LastIndexOf(' ')).Trim();
        }
        else if (low.EndsWith(" ms"))
        {
            mult = 0.001;
            expr = raw.Substring(0, raw.Length - 3).Trim();
        }
        else if (low.EndsWith(" seconds") || low.EndsWith(" second") || low.EndsWith(" secs") || low.EndsWith(" sec"))
        {
            mult = 1.0;
            expr = raw.Substring(0, raw.LastIndexOf(' ')).Trim();
        }
        else if (low.EndsWith(" minutes") || low.EndsWith(" minute") || low.EndsWith(" mins") || low.EndsWith(" min"))
        {
            mult = 60.0;
            expr = raw.Substring(0, raw.LastIndexOf(' ')).Trim();
        }
        else if (low.EndsWith(" ticks") || low.EndsWith(" tick"))
        {
            mult = 1.0 / 64.0;
            expr = raw.Substring(0, raw.LastIndexOf(' ')).Trim();
        }
        if (expr.IndexOf('{') >= 0 || expr.IndexOf('(') >= 0 || expr.IndexOf("loop-", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            double val = evalNum(expr, context);
            if (!double.IsNaN(val) && val > 0) return val * mult;
        }
        return parseDuration(expand(raw, context));
    }

    private static List<string> SplitTokens(string s)
    {
        var list = new List<string>();
        int depth = 0, brace = 0;
        bool inStr = false;
        int start = -1;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '"' && (i == 0 || s[i - 1] != '\\')) inStr = !inStr;
            if (!inStr)
            {
                if (c == '(') depth++;
                else if (c == ')') depth = Math.Max(0, depth - 1);
                else if (c == '{') brace++;
                else if (c == '}') brace = Math.Max(0, brace - 1);
            }
            if (!inStr && depth == 0 && brace == 0 && char.IsWhiteSpace(c))
            {
                if (start >= 0)
                {
                    list.Add(s.Substring(start, i - start));
                    start = -1;
                }
            }
            else if (start < 0)
            {
                start = i;
            }
        }
        if (start >= 0) list.Add(s.Substring(start));
        return list;
    }

    private void doColor(string rest, ScriptContext context)
    {
        var (who, rgbPart) = SplitFirst(rest, " to ");
        List<string> rgb;
        if (rgbPart == null)
        {
            var tokens = SplitTokens(rest.Trim());
            if (tokens.Count < 4) throw new Exception("usage: color <entity> to <r> <g> <b> [<a>]");
            int aIdx = tokens.Count >= 5 ? tokens.Count - 4 : tokens.Count - 3;
            who = string.Join(" ", tokens.Take(aIdx));
            rgb = tokens.Skip(aIdx).ToList();
        }
        else
        {
            rgb = SplitTokens(rgbPart);
        }
        if (rgb.Count < 3) throw new Exception("usage: color <entity> to <r> <g> <b> [<a>]");
        int r = ToInt(eval(rgb[0], context));
        int g = ToInt(eval(rgb[1], context));
        int b = ToInt(eval(rgb[2], context));
        int a = rgb.Count >= 4 ? ToInt(eval(rgb[3], context)) : 255;
        setEntityColor(eval(who, context), r, g, b, a);
    }

    private void doVisibility(string rest, ScriptContext context, bool hidden)
    {
        string body = rest.Trim();
        string low = body.ToLower();

        if (low.StartsWith("glow of "))
        {
            string glowBody = body.Substring("glow of ".Length);
            var (whoExpr, viewerExpr) = hidden ? SplitFirst(glowBody, " from ") : SplitFirst(glowBody, " to ");
            if (viewerExpr == null) throw new Exception(hidden ? "usage: hide glow of <target> from <viewer|all|enemies|teammates>" : "usage: show glow of <target> to <viewer|all|enemies|teammates>");
            var target = toController(eval(whoExpr, context));
            if (target == null || !target.IsValid || !glowEntries.TryGetValue(target.Slot, out var entry))
                return;
            string vLow = viewerExpr.Trim().ToLower();
            if (vLow is "all" or "everyone" or "enemies" or "enemy" or "teammates" or "team" or "allies")
                applyGlowViewer(entry, vLow, null, !hidden);
            else
                applyGlowViewer(entry, null, toController(eval(viewerExpr, context)), !hidden);
            return;
        }

        if (hidden)
        {
            var (whoExpr, fromExpr) = SplitFirst(body, " from ");
            if (fromExpr != null)
            {
                string fLow = fromExpr.Trim().ToLower();
                if (fLow is "all" or "everyone" or "enemies" or "enemy" or "teammates" or "team" or "allies")
                    hideTargetFrom(eval(whoExpr, context), fLow, null);
                else
                    hideTargetFrom(eval(whoExpr, context), "", toController(eval(fromExpr, context)));
                return;
            }
        }
        else
        {
            var (whoExpr, toExpr) = SplitFirst(body, " to ");
            if (toExpr != null)
            {
                string tLow = toExpr.Trim().ToLower();
                if (tLow is "all" or "everyone" or "enemies" or "enemy" or "teammates" or "team" or "allies")
                    showTargetTo(eval(whoExpr, context), tLow, null);
                else
                    showTargetTo(eval(whoExpr, context), "", toController(eval(toExpr, context)));
                return;
            }
        }

        setEntityInvisible(eval(body, context), hidden);
    }

    private void doScale(string rest, ScriptContext context)
    {
        var (who, sizeExpr) = SplitFirst(rest, " to ");
        if (sizeExpr == null) throw new Exception("usage: scale <entity> to <size>");
        setEntityScale(eval(who, context), (float)evalNum(sizeExpr, context));
    }

    private CCSCustomHudLayout? toHudLayout(object? val)
    {
        if (val is CCSCustomHudLayout l) return l.IsValid ? l : null;
        var ent = toEntity(val);
        if (ent != null && ent.IsValid) return new CCSCustomHudLayout(ent.Handle);
        return null;
    }

    private void doHud(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        string lower = body.ToLower();

        if (lower.StartsWith("set input capture "))
        {
            string s = body.Substring("set input capture ".Length).Trim();
            if (s.ToLower().StartsWith("to ")) s = s.Substring(3).Trim();
            var (valExpr, forAndOn) = SplitFirst(s, " for ");
            if (forAndOn == null) throw new Exception("usage: hud set input capture to <bool> for <player> on <layout>");
            var (playerExpr, layoutExpr) = SplitFirst(forAndOn, " on ");
            if (layoutExpr == null) throw new Exception("usage: hud set input capture to <bool> for <player> on <layout>");
            var p = toController(eval(playerExpr, context));
            var layout = toHudLayout(eval(layoutExpr, context));
            if (p != null && p.IsValid && layout != null)
                layout.SetInputCaptureEnabled(p, evalBool(valExpr, context));
            return;
        }

        if (lower.StartsWith("set class "))
        {
            string s = body.Substring("set class ".Length).Trim();
            var (clsExpr, afterOn) = SplitFirst(s, " on ");
            if (afterOn == null) throw new Exception("usage: hud set class <cls> on <panel> to <bool> for <player> on <layout>");
            var (panelExpr, afterTo) = SplitFirst(afterOn, " to ");
            if (afterTo == null) throw new Exception("usage: hud set class <cls> on <panel> to <bool> for <player> on <layout>");
            var (onExpr, afterFor) = SplitFirst(afterTo, " for ");
            if (afterFor == null) throw new Exception("usage: hud set class <cls> on <panel> to <bool> for <player> on <layout>");
            var (playerExpr, layoutExpr) = SplitFirst(afterFor, " on ");
            if (layoutExpr == null) throw new Exception("usage: hud set class <cls> on <panel> to <bool> for <player> on <layout>");
            var p = toController(eval(playerExpr, context));
            var layout = toHudLayout(eval(layoutExpr, context));
            if (p != null && p.IsValid && layout != null)
                layout.SetHasClassForPlayer(p, evalStr(panelExpr, context), evalStr(clsExpr, context), evalBool(onExpr, context));
            return;
        }

        if (lower.StartsWith("set var "))
        {
            string s = body.Substring("set var ".Length).Trim();
            var (nameExpr, afterOn) = SplitFirst(s, " on ");
            if (afterOn == null) throw new Exception("usage: hud set var <name> on <panel> to <val> for <player> on <layout>");
            var (panelExpr, afterTo) = SplitFirst(afterOn, " to ");
            if (afterTo == null) throw new Exception("usage: hud set var <name> on <panel> to <val> for <player> on <layout>");
            var (valExpr, afterFor) = SplitFirst(afterTo, " for ");
            if (afterFor == null) throw new Exception("usage: hud set var <name> on <panel> to <val> for <player> on <layout>");
            var (playerExpr, layoutExpr) = SplitFirst(afterFor, " on ");
            if (layoutExpr == null) throw new Exception("usage: hud set var <name> on <panel> to <val> for <player> on <layout>");
            var p = toController(eval(playerExpr, context));
            var layout = toHudLayout(eval(layoutExpr, context));
            if (p != null && p.IsValid && layout != null)
                layout.SetDialogVariableStringForPlayer(p, evalStr(panelExpr, context), evalStr(nameExpr, context), evalStr(valExpr, context));
            return;
        }

        throw new Exception("usage: hud set class|var|input capture ...");
    }

    private void doSaveJson(string body, ScriptContext context)
    {
        var (valExpr, toExpr) = SplitFirst(body, " to ");
        if (toExpr == null) throw new Exception("usage: save json <value> to \"<name>\"");
        saveJsonData(evalStr(toExpr, context), eval(valExpr, context));
    }

    private string safeDataPath(string name)
    {
        string clean = new string(name.Where(ch => char.IsLetterOrDigit(ch) || ch == '_' || ch == '-').ToArray());
        if (string.IsNullOrEmpty(clean)) clean = "data";
        string dir = Path.Combine(ModuleDirectory, "data");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, clean + ".json");
    }

    private static object? toJsonClean(object? v)
    {
        if (v == null || v is string || v is bool || v is double || v is int || v is float || v is long) return v;
        if (v is List<object?> l) return l.Select(toJsonClean).ToList();
        if (v is Dictionary<string, object?> d) return d.ToDictionary(kv => kv.Key, kv => toJsonClean(kv.Value));
        return Str(v);
    }

    private static object? fromJsonElement(System.Text.Json.JsonElement el)
    {
        switch (el.ValueKind)
        {
            case System.Text.Json.JsonValueKind.Object:
                var d = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in el.EnumerateObject()) d[p.Name] = fromJsonElement(p.Value);
                return d;
            case System.Text.Json.JsonValueKind.Array:
                var l = new List<object?>();
                foreach (var item in el.EnumerateArray()) l.Add(fromJsonElement(item));
                return l;
            case System.Text.Json.JsonValueKind.String: return el.GetString();
            case System.Text.Json.JsonValueKind.Number: return el.GetDouble();
            case System.Text.Json.JsonValueKind.True: return true;
            case System.Text.Json.JsonValueKind.False: return false;
            default: return null;
        }
    }

    public void saveJsonData(string name, object? val)
    {
        string path = safeDataPath(name);
        File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(toJsonClean(val), new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    }

    public object? loadJsonData(string name)
    {
        string path = safeDataPath(name);
        if (!File.Exists(path)) return null;
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        return fromJsonElement(doc.RootElement);
    }

    private void doDispatchSpawn(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        if (body.ToLower().StartsWith("spawn "))
            body = body.Substring("spawn ".Length).Trim();
        var ent = toEntity(eval(body, context));
        if (ent != null && ent.IsValid)
            ent.DispatchSpawn();
    }

    private void doAcceptInput(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        if (body.ToLower().StartsWith("input "))
            body = body.Substring("input ".Length);
        var (inputAndVal, onExpr) = SplitFirst(body, " on ");
        if (onExpr == null) throw new Exception("usage: fire input \"<name>\" [with \"<val>\"] on <entity>");
        var (inputExpr, valExpr) = SplitFirst(inputAndVal, " with ");
        string input = evalStr(inputExpr, context);
        string val = valExpr != null ? evalStr(valExpr, context) : "";
        var ent = toEntity(eval(onExpr, context));
        if (ent != null && ent.IsValid)
            ent.AcceptInput(input, null, null, val, 0);
    }

    private void doExplode(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        if (body.ToLower().StartsWith("at "))
            body = body.Substring("at ".Length);

        double radius = 300;
        double dmg = 100;
        double knockback = 0;
        CCSPlayerController? owner = context.Player;

        var (beforeFrom, fromExpr) = SplitFirst(body, " from ");
        if (fromExpr != null)
        {
            body = beforeFrom;
            owner = toController(eval(fromExpr, context));
        }

        var (beforeKb, kbExpr) = SplitFirst(body, " knockback ");
        if (kbExpr != null)
        {
            body = beforeKb;
            knockback = evalNum(kbExpr, context);
        }

        var (beforeRad, radExpr) = SplitFirst(body, " radius ");
        if (radExpr != null)
        {
            body = beforeRad;
            radius = evalNum(radExpr, context);
        }

        var (posExpr, dmgExpr) = SplitFirst(body, " damage ");
        if (dmgExpr != null)
        {
            body = posExpr;
            dmg = evalNum(dmgExpr, context);
        }

        Vector3 center = ToVec(eval(body, context));
        var particle = Utilities.CreateEntityByName<CParticleSystem>("info_particle_system");
        if (particle != null)
        {
            particle.EffectName = "particles/explosions_fx/explosion_c4_500.vpcf";
            particle.StartActive = true;
            particle.Teleport(new VectorCS(center.X, center.Y, center.Z), new QAngle(0, 0, 0), new VectorCS(0, 0, 0));
            particle.DispatchSpawn();
            particle.AcceptInput("Start", null, null, "", 0);
            AddTimer(3.0f, () => { if (particle.IsValid) particle.Remove(); });
        }

        if (radius > 0)
        {
            foreach (var p in Utilities.GetPlayers())
            {
                if (!p.IsValid || !p.PawnIsAlive) continue;
                var pw = p.PlayerPawn?.Value;
                if (pw == null || pw.AbsOrigin == null) continue;
                Vector3 ppos = new Vector3(pw.AbsOrigin.X, pw.AbsOrigin.Y, pw.AbsOrigin.Z + 36f);
                Vector3 delta = ppos - center;
                float dist = delta.Length();
                if (dist > radius) continue;
                float falloff = Math.Clamp(1.0f - (dist / (float)radius), 0.15f, 1.0f);

                bool isSelf = owner != null && owner.IsValid && p.Slot == owner.Slot;
                bool isTeammate = owner != null && owner.IsValid && !isSelf && p.TeamNum == owner.TeamNum;

                if (knockback > 0 && !isTeammate)
                {
                    Vector3 dir = dist > 1f ? Vector3.Normalize(delta) : Vector3.UnitZ;
                    float scale = (float)knockback * falloff;
                    var curVel = pw.AbsVelocity;
                    float vx = (curVel != null ? curVel.X : 0f) + dir.X * scale;
                    float vy = (curVel != null ? curVel.Y : 0f) + dir.Y * scale;
                    float vz = (curVel != null ? curVel.Z : 0f) + Math.Max(dir.Z * scale, scale * 0.4f);
                    pw.Teleport(null, null, new VectorCS(vx, vy, vz));
                }

                if (dmg > 0 && !isTeammate)
                {
                    int hit = (int)Math.Round(dmg * falloff);
                    if (hit <= 0) continue;
                    if (!isSelf && owner != null && owner.IsValid)
                    {
                        TakeFakeDamage(owner, p, hit);
                    }
                    else if (pw.Health - hit <= 0)
                    {
                        p.CommitSuicide(true, true);
                    }
                    else
                    {
                        pw.Health -= hit;
                        notifyChange(pw, "CBaseEntity", "m_iHealth");
                    }
                }
            }
        }
    }

    private void doShake(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        double dur = 2.0;
        double amp = 10.0;

        var (beforeDur, durPart) = SplitFirst(body, " for ");
        if (durPart != null)
        {
            body = beforeDur;
            dur = parseDuration(durPart.Trim());
        }

        var (whoExpr, ampPart) = SplitFirst(body, " amplitude ");
        if (ampPart != null)
        {
            body = whoExpr;
            amp = evalNum(ampPart, context);
        }

        var p = toController(eval(body, context));
        var pos = p?.PlayerPawn?.Value?.AbsOrigin;
        if (p == null || !p.IsValid || pos == null) return;

        var shake = Utilities.CreateEntityByName<CEnvShake>("env_shake");
        if (shake == null) return;
        shake.Amplitude = (float)amp;
        shake.Frequency = 40f;
        shake.Duration = (float)dur;
        shake.Radius = 256f;
        shake.Teleport(new VectorCS(pos.X, pos.Y, pos.Z), new QAngle(0, 0, 0), new VectorCS(0, 0, 0));
        shake.DispatchSpawn();
        shake.AcceptInput("StartShake", null, null, "", 0);
        AddTimer((float)dur + 0.5f, () => { if (shake.IsValid) shake.Remove(); });
    }

    private void doFade(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        double dur = 1.5;

        var (beforeDur, durPart) = SplitFirst(body, " for ");
        if (durPart != null)
        {
            body = beforeDur;
            dur = evalDuration(durPart.Trim(), context);
        }

        var (whoExpr, colorPart) = SplitFirst(body, " color ");
        if (colorPart == null) throw new Exception("fade needs 'color r g b'");

        var rgb = SplitTokens(colorPart);
        if (rgb.Count < 3) throw new Exception("fade needs r g b values");
        int r = Math.Clamp(ToInt(eval(rgb[0], context)), 0, 255);
        int g = Math.Clamp(ToInt(eval(rgb[1], context)), 0, 255);
        int b = Math.Clamp(ToInt(eval(rgb[2], context)), 0, 255);
        int a = rgb.Count >= 4 ? Math.Clamp(ToInt(eval(rgb[3], context)), 0, 255) : 200;

        if (whoExpr.Trim().Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var p in Utilities.GetPlayers())
                if (p.IsValid) sendFade(p, r, g, b, a, dur);
            return;
        }
        if (toController(eval(whoExpr, context)) is CCSPlayerController target && target.IsValid)
            sendFade(target, r, g, b, a, dur);
    }

    private void doPrecache(string rest, ScriptContext context)
    {
        context.Manifest?.AddResource(evalStr(rest.Trim(), context));
    }

    private void doGrant(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        if (body.ToLower().StartsWith("permission "))
            body = body.Substring("permission ".Length);
        var (permExpr, toExpr) = SplitFirst(body, " to ");
        if (toExpr == null) throw new Exception("usage: grant permission \"<flag>\" to <player>");
        if (toController(eval(toExpr, context)) is CCSPlayerController p && p.IsValid)
            AdminManager.AddPlayerPermissions(p, evalStr(permExpr, context));
    }

    private void doRevoke(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        if (body.ToLower().StartsWith("permission "))
            body = body.Substring("permission ".Length);
        var (permExpr, fromExpr) = SplitFirst(body, " from ");
        if (fromExpr == null) throw new Exception("usage: revoke permission \"<flag>\" from <player>");
        if (toController(eval(fromExpr, context)) is CCSPlayerController p && p.IsValid)
            AdminManager.RemovePlayerPermissions(p, evalStr(permExpr, context));
    }

    private void doTerminateRound(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        if (body.ToLower().StartsWith("round"))
            body = body.Substring("round".Length).Trim();

        double delay = 3.0;
        int reasonId = (int)RoundEndReason.RoundDraw;

        var (beforeReason, reasonExpr) = SplitFirst(body, " with reason ");
        if (reasonExpr != null)
        {
            body = beforeReason;
            reasonId = ToInt(eval(reasonExpr, context));
        }

        if (body.ToLower().StartsWith("in "))
            delay = evalDuration(body.Substring(3).Trim(), context);

        var gr = gameRules();
        gr?.TerminateRound((float)delay, (RoundEndReason)reasonId);
    }

    private void doSend(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        string low = body.ToLower();

        string? mode;
        if (low.StartsWith("center html "))
        {
            mode = "html";
            body = body.Substring("center html ".Length);
        }
        else if (low.StartsWith("center alert "))
        {
            mode = "alert";
            body = body.Substring("center alert ".Length);
        }
        else if (low.StartsWith("center "))
        {
            mode = "center";
            body = body.Substring("center ".Length);
        }
        else if (low.StartsWith("chat "))
        {
            mode = "chat";
            body = body.Substring("chat ".Length);
        }
        else if (low.StartsWith("console "))
        {
            mode = "console";
            body = body.Substring("console ".Length);
        }
        else
        {
            throw new Exception("usage: send center html|center alert|center|chat|console \"<text>\" to <player>");
        }

        var (msgExpr, toExpr) = SplitFirst(body, " to ");
        if (toExpr == null)
            throw new Exception("usage: send ... to <player>");

        string text = Str(eval(msgExpr, context));
        if (toController(eval(toExpr, context)) is not CCSPlayerController p || !p.IsValid)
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

    private void doBroadcast(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        string low = body.ToLower();

        if (low.StartsWith("center html "))
        {
            string msg = Str(eval(body.Substring("center html ".Length), context));
            foreach (var p in Utilities.GetPlayers()) if (p.IsValid) p.PrintToCenterHtml(msg);
            return;
        }
        if (low.StartsWith("center alert "))
        {
            string msg = Str(eval(body.Substring("center alert ".Length), context));
            foreach (var p in Utilities.GetPlayers()) if (p.IsValid) p.PrintToCenterAlert(msg);
            return;
        }
        if (low.StartsWith("center "))
        {
            string msg = Str(eval(body.Substring("center ".Length), context));
            foreach (var p in Utilities.GetPlayers()) if (p.IsValid) p.PrintToCenter(msg);
            return;
        }
        if (low.StartsWith("console "))
        {
            string msg = Str(eval(body.Substring("console ".Length), context));
            foreach (var p in Utilities.GetPlayers()) if (p.IsValid) p.PrintToConsole(msg);
            return;
        }
        if (low.StartsWith("chat "))
            body = body.Substring("chat ".Length);
        Server.PrintToChatAll(Str(eval(body, context)));
    }

    private void doSpawn(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        string low = body.ToLower();

        if (low.StartsWith("light "))
        {
            spawnLight(body.Substring("light ".Length), context);
            return;
        }

        if (low.StartsWith("prop "))
        {
            spawnProp(body.Substring("prop ".Length), context);
            return;
        }

        if (low.StartsWith("entity "))
        {
            spawnEntity(body.Substring("entity ".Length), context);
            return;
        }

        if (low.StartsWith("particle "))
            body = body.Substring("particle ".Length);
        else
            throw new Exception("expected particle, prop, entity, or light after spawn");

        double life = 0;
        var (beforeLife, durPart) = SplitFirst(body, " for ");
        if (durPart != null)
        {
            body = beforeLife;
            life = parseDuration(durPart.Trim());
        }

        CBaseEntity? parentEnt = null;
        Vector3 at;
        string path;

        var (pathOnExpr, onExpr) = SplitFirst(body, " on ");
        if (onExpr != null)
        {
            path = Str(eval(pathOnExpr, context));
            parentEnt = toEntity(eval(onExpr, context));
            if (parentEnt == null || !parentEnt.IsValid || parentEnt.AbsOrigin == null)
                return;
            float zOff = parentEnt.IsPlayerPawn() ? 32f : 0f;
            at = new Vector3(parentEnt.AbsOrigin.X, parentEnt.AbsOrigin.Y, parentEnt.AbsOrigin.Z + zOff);
        }
        else
        {
            var (pathExpr, afterPath) = SplitFirst(body, " at ");
            if (afterPath == null)
                throw new Exception("spawn particle needs 'at' or 'on'");
            path = Str(eval(pathExpr, context));
            at = ToVec(eval(afterPath, context));
        }

        var particle = Utilities.CreateEntityByName<CParticleSystem>("info_particle_system");
        if (particle == null)
            return;

        particle.EffectName = path;
        particle.StartActive = true;
        particle.Teleport(new VectorCS(at.X, at.Y, at.Z), new QAngle(0, 0, 0), new VectorCS(0, 0, 0));
        particle.DispatchSpawn();
        if (parentEnt != null && parentEnt.IsValid)
            particle.AcceptInput("SetParent", parentEnt, null, "!activator", 0);
        particle.AcceptInput("Start", null, null, "", 0);
        context.Binds["last spawned"] = particle;

        if (life > 0)
            AddTimer((float)life, () => { if (particle.IsValid) particle.Remove(); });
    }

    private void spawnProp(string body, ScriptContext context)
    {
        var (modelExpr, afterModel) = SplitFirst(body, " at ");
        if (afterModel == null) throw new Exception("spawn prop needs 'at'");

        double life = 0;
        string posExpr = afterModel;
        var (posPart, durPart) = SplitFirst(afterModel, " for ");
        if (durPart != null)
        {
            posExpr = posPart;
            life = parseDuration(durPart.Trim());
        }

        string model = evalStr(modelExpr, context);
        Vector3 at = ToVec(eval(posExpr, context));

        var prop = Utilities.CreateEntityByName<CDynamicProp>("prop_dynamic_override");
        if (prop == null) return;
        prop.Teleport(new VectorCS(at.X, at.Y, at.Z), new QAngle(0, 0, 0), new VectorCS(0, 0, 0));
        prop.DispatchSpawn();
        prop.SetModel(model);
        context.Binds["last spawned"] = prop;

        if (life > 0)
            AddTimer((float)life, () => { if (prop.IsValid) prop.Remove(); });
    }

    private void spawnEntity(string body, ScriptContext context)
    {
        var (nameExpr, afterName) = SplitFirst(body, " at ");
        if (afterName == null) throw new Exception("spawn entity needs 'at'");

        double life = 0;
        string posExpr = afterName;
        var (posPart, durPart) = SplitFirst(afterName, " for ");
        if (durPart != null)
        {
            posExpr = posPart;
            life = parseDuration(durPart.Trim());
        }

        string name = evalStr(nameExpr, context);
        Vector3 at = ToVec(eval(posExpr, context));

        var ent = Utilities.CreateEntityByName<CBaseEntity>(name);
        if (ent == null) return;
        ent.Teleport(new VectorCS(at.X, at.Y, at.Z), new QAngle(0, 0, 0), new VectorCS(0, 0, 0));
        ent.DispatchSpawn();
        context.Binds["last spawned"] = ent;

        if (life > 0)
            AddTimer((float)life, () => { if (ent.IsValid) ent.Remove(); });
    }

    private void spawnLight(string body, ScriptContext context)
    {
        string rem = body.Trim();
        if (rem.ToLower().StartsWith("at "))
            rem = rem.Substring(3).Trim();

        double life = 0;
        var (beforeLife, durPart) = SplitFirst(rem, " for ");
        if (durPart != null)
        {
            rem = beforeLife;
            life = parseDuration(durPart.Trim());
        }

        double radius = 250;
        var (beforeRad, radPart) = SplitFirst(rem, " radius ");
        if (radPart != null)
        {
            rem = beforeRad;
            radius = evalNum(radPart, context);
        }

        double brightness = 3.0;
        var (beforeBright, brightPart) = SplitFirst(rem, " brightness ");
        if (brightPart != null)
        {
            rem = beforeBright;
            brightness = evalNum(brightPart, context);
        }

        Color col = Color.FromArgb(255, 255, 220, 160);
        var (posExpr, colorPart) = SplitFirst(rem, " color ");
        if (colorPart != null)
        {
            rem = posExpr;
            var rgb = SplitTokens(colorPart);
            if (rgb.Count >= 3)
                col = Color.FromArgb(255, Math.Clamp(ToInt(eval(rgb[0], context)), 0, 255), Math.Clamp(ToInt(eval(rgb[1], context)), 0, 255), Math.Clamp(ToInt(eval(rgb[2], context)), 0, 255));
        }

        Vector3 at = ToVec(eval(rem, context));
        var light = Utilities.CreateEntityByName<CBarnLight>("light_barn");
        if (light == null) return;
        light.Enabled = true;
        light.Color = col;
        light.Brightness = (float)brightness;
        light.Range = (float)radius;
        light.Teleport(new VectorCS(at.X, at.Y, at.Z), new QAngle(0, 0, 0), new VectorCS(0, 0, 0));
        light.DispatchSpawn();
        context.Binds["last spawned"] = light;

        if (life > 0)
            AddTimer((float)life, () => { if (light.IsValid) light.Remove(); });
    }

    private void doPlay(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        if (body.ToLower().StartsWith("sound "))
            body = body.Substring("sound ".Length);
        else
            throw new Exception("expected 'sound' after play");

        double vol = 1.0;
        var (beforeVol, volPart) = SplitFirst(body, " volume ");
        if (volPart != null)
        {
            string sep = " on ";
            var (vExpr, tail) = SplitFirst(volPart, sep);
            if (tail == null)
            {
                sep = " to ";
                (vExpr, tail) = SplitFirst(volPart, sep);
            }
            if (tail == null)
            {
                sep = " at ";
                (vExpr, tail) = SplitFirst(volPart, sep);
            }
            vol = Math.Clamp(evalNum(vExpr, context), 0.01, 1.0);
            body = tail != null ? beforeVol + sep + tail : beforeVol;
        }

        var (soundOnExpr, onExpr) = SplitFirst(body, " on ");
        if (onExpr != null)
        {
            string pathOn = Str(eval(soundOnExpr, context));
            var ent = toEntity(eval(onExpr, context));
            if (ent == null || !ent.IsValid) return;
            if (!pathOn.StartsWith("sounds/", StringComparison.OrdinalIgnoreCase) && !pathOn.EndsWith(".vsnd", StringComparison.OrdinalIgnoreCase))
            {
                var filter = new RecipientFilter(Utilities.GetPlayers().Where(p => p.IsValid).ToArray());
                ent.EmitSound(pathOn, filter, (float)vol, 1.0f);
                return;
            }
            var eo = ent.AbsOrigin;
            if (eo == null) return;
            var epos = new Vector3(eo.X, eo.Y, eo.Z);
            foreach (var p in Utilities.GetPlayers())
            {
                if (!p.IsValid) continue;
                var o = p.PlayerPawn?.Value?.AbsOrigin;
                if (o == null) continue;
                if (Vector3.Distance(epos, new Vector3(o.X, o.Y, o.Z)) <= 2200f)
                    emitSound(p, pathOn, vol);
            }
            return;
        }

        var (soundAtExpr, atExpr) = SplitFirst(body, " at ");
        if (atExpr != null)
        {
            string pathAt = Str(eval(soundAtExpr, context));
            Vector3 at = ToVec(eval(atExpr, context));
            foreach (var p in Utilities.GetPlayers())
            {
                if (!p.IsValid) continue;
                var o = p.PlayerPawn?.Value?.AbsOrigin;
                if (o == null) continue;
                float dist = Vector3.Distance(at, new Vector3(o.X, o.Y, o.Z));
                if (dist <= 2200f)
                {
                    double factor = 1.0 - (dist / 2200.0);
                    double scaled = Math.Clamp(vol * factor * factor, 0.04, 1.0);
                    emitSound(p, pathAt, scaled);
                }
            }
            return;
        }

        var (soundExpr, toExpr) = SplitFirst(body, " to ");
        if (toExpr == null)
            throw new Exception("play sound needs 'to' or 'at'");

        string path = Str(eval(soundExpr, context));
        string dest = toExpr.Trim().ToLower();

        if (dest == "all" || dest == "everyone")
        {
            foreach (var p in Utilities.GetPlayers())
                emitSound(p, path, vol);
            return;
        }

        if (toController(eval(toExpr, context)) is CCSPlayerController target && target.IsValid)
            emitSound(target, path, vol);
    }

    private static void emitSound(CCSPlayerController player, string path, double volume = 1.0)
    {
        if (!player.IsValid)
            return;
        if (path.StartsWith("sounds/", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".vsnd", StringComparison.OrdinalIgnoreCase))
        {
            player.ExecuteClientCommand($"play {path}");
            return;
        }
        var pawn = player.PlayerPawn?.Value;
        if (pawn == null || !pawn.IsValid)
            return;
        pawn.EmitSound(path, new RecipientFilter(new[] { player }), (float)volume, 1.0f);
    }

    private void doExecute(string rest, ScriptContext context)
    {
        string body = rest.Trim();

        if (body.ToLower().StartsWith("client command from server "))
        {
            var (cmdExpr, forExpr) = SplitFirst(body.Substring("client command from server ".Length), " for ");
            string cmd = Str(eval(cmdExpr, context));
            if (forExpr != null && toController(eval(forExpr, context)) is CCSPlayerController p && p.IsValid)
                p.ExecuteClientCommandFromServer(cmd);
            return;
        }

        if (body.ToLower().StartsWith("client command "))
        {
            var (cmdExpr, forExpr) = SplitFirst(body.Substring("client command ".Length), " for ");
            string cmd = Str(eval(cmdExpr, context));
            if (forExpr != null && toController(eval(forExpr, context)) is CCSPlayerController p && p.IsValid)
                p.ExecuteClientCommand(cmd);
            return;
        }

        if (body.ToLower().StartsWith("command "))
            body = body.Substring("command ".Length);
        Server.ExecuteCommand(Str(eval(body, context)));
    }

    private void startNamedTimer(Stmt stmt, ScriptContext context)
    {
        string spec = stmt.Text;
        bool repeat;
        string namePart, schedPart;

        int every = spec.IndexOf(" every ", StringComparison.OrdinalIgnoreCase);
        int after = spec.IndexOf(" after ", StringComparison.OrdinalIgnoreCase);
        if (every >= 0)
        {
            namePart = spec.Substring(0, every);
            schedPart = spec.Substring(every + 7);
            repeat = true;
        }
        else if (after >= 0)
        {
            namePart = spec.Substring(0, after);
            schedPart = spec.Substring(after + 7);
            repeat = false;
        }
        else
        {
            throw new Exception("start timer needs 'every' or 'after'");
        }

        string name = evalStr(namePart, context);
        double secs = parseDuration(expand(schedPart.Trim(), context));
        var snap = snapshotContext(context);
        var body = stmt.Children;

        if (namedTimers.TryGetValue(name, out var existing))
            existing.Kill();

        var timer = AddTimer((float)secs, () =>
        {
            try
            {
                runBlock(body, snapshotContext(snap));
            }
            catch (Exception e)
            {
                Console.WriteLine($"CSkript timer '{name}' error: {e.Message}");
            }
        }, repeat ? TimerFlags.REPEAT : null);

        namedTimers[name] = timer;
    }

    private void doCancel(string rest, ScriptContext context)
    {
        string arg = rest.Trim();

        if (arg.Equals("damage", StringComparison.OrdinalIgnoreCase))
        {
            context.DamageCancelled = true;
            return;
        }

        if (arg.Equals("chat", StringComparison.OrdinalIgnoreCase))
        {
            context.ChatCancelled = true;
            return;
        }

        if (arg.Equals("event", StringComparison.OrdinalIgnoreCase))
        {
            context.EventCancelled = true;
            return;
        }

        if (arg.Equals("command", StringComparison.OrdinalIgnoreCase))
        {
            context.CommandCancelled = true;
            return;
        }

        if (arg.Equals("output", StringComparison.OrdinalIgnoreCase))
        {
            context.OutputCancelled = true;
            return;
        }

        if (arg.ToLower().StartsWith("timer "))
        {
            string name = evalStr(arg.Substring("timer ".Length).Trim(), context);
            if (namedTimers.TryGetValue(name, out var timer))
            {
                timer.Kill();
                namedTimers.Remove(name);
            }
            return;
        }

        throw new Exception("usage: cancel damage | cancel chat | cancel timer \"<name>\"");
    }

    private void doClose(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        if (body.ToLower().StartsWith("menu for "))
            body = body.Substring("menu for ".Length).Trim();
        if (toController(eval(body, context)) is CCSPlayerController p && p.IsValid)
            MenuManager.CloseActiveMenu(p);
    }

    private void doOpen(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        string mode = "chat";

        if (body.ToLower().StartsWith("html menu "))
        {
            mode = "html";
            body = body.Substring("html menu ".Length);
        }
        else if (body.ToLower().StartsWith("console menu "))
        {
            mode = "console";
            body = body.Substring("console menu ".Length);
        }
        else if (body.ToLower().StartsWith("chat menu "))
        {
            body = body.Substring("chat menu ".Length);
        }
        else if (body.ToLower().StartsWith("menu "))
        {
            body = body.Substring("menu ".Length);
        }
        else
        {
            throw new Exception("expected 'menu' after open");
        }

        var (nameExpr, forExpr) = SplitFirst(body, " for ");
        if (forExpr == null)
            throw new Exception("usage: open [chat|html|console] menu \"<name>\" for <player>");

        string name = evalStr(nameExpr, context);
        if (!menuDefs.TryGetValue(name, out var def))
            return;
        if (toController(eval(forExpr, context)) is CCSPlayerController player && player.IsValid)
            openMenu(def, player, mode, context);
    }

    private void openMenu(MenuDef def, CCSPlayerController player, string mode, ScriptContext callerCtx)
    {
        string title = expand(def.Title, callerCtx);
        if (mode == "html")
        {
            var menu = new CenterHtmlMenu(title, this);
            foreach (var opt in def.Options)
            {
                var captured = opt;
                string src = def.Source;
                menu.AddMenuOption(expand(captured.Display, callerCtx), (p, o) => runMenuOption(captured, p, src), false);
            }
            MenuManager.OpenCenterHtmlMenu(this, player, menu);
        }
        else if (mode == "console")
        {
            var menu = new ConsoleMenu(title);
            foreach (var opt in def.Options)
            {
                var captured = opt;
                string src = def.Source;
                menu.AddMenuOption(expand(captured.Display, callerCtx), (p, o) => runMenuOption(captured, p, src), false);
            }
            MenuManager.OpenConsoleMenu(player, menu);
        }
        else
        {
            var menu = new ChatMenu(title);
            foreach (var opt in def.Options)
            {
                var captured = opt;
                string src = def.Source;
                menu.AddMenuOption(expand(captured.Display, callerCtx), (p, o) => runMenuOption(captured, p, src), false);
            }
            MenuManager.OpenChatMenu(player, menu);
        }
    }

    private void runMenuOption(MenuOption opt, CCSPlayerController player, string source)
    {
        var context = new ScriptContext { Player = player, Source = source };
        context.Binds["player"] = player;
        context.Binds["sender"] = player;
        try
        {
            if (opt.CallbackFunc != null)
                invokeFunction(opt.CallbackFunc, opt.CallbackArgs ?? new List<object?>(), context);
            else
                runBlock(opt.Body, context);
        }
        catch (Exception e)
        {
            Console.WriteLine($"CSkript menu option error: {e.Message}");
        }
    }

    private void doDraw(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        string low = body.ToLower();

        if (low.StartsWith("text "))
        {
            drawText(body.Substring(5).Trim(), context);
            return;
        }

        if (!low.StartsWith("beam "))
            throw new Exception("expected 'beam' or 'text' after draw");
        body = body.Substring("beam ".Length).Trim();

        if (body.ToLower().StartsWith("from "))
            body = body.Substring("from ".Length);

        var (fromExpr, rem) = SplitFirst(body, " to ");
        if (rem == null)
            throw new Exception("usage: draw beam from <a> to <b> ...");

        double life = 0;
        var (beforeDur, durPart) = SplitFirst(rem, " for ");
        if (durPart != null)
        {
            rem = beforeDur;
            life = evalDuration(durPart.Trim(), context);
        }

        string? colorExpr = null;
        var (beforeColor, colorPart) = SplitFirst(rem, " color ");
        if (colorPart != null)
        {
            rem = beforeColor;
            colorExpr = colorPart;
        }

        string? widthExpr = null;
        var (toExpr, widthPart) = SplitFirst(rem, " width ");
        if (widthPart != null)
        {
            rem = toExpr;
            widthExpr = widthPart;
        }

        var start = ToVec(eval(fromExpr, context));
        var end = ToVec(eval(rem, context));

        float width = widthExpr != null ? (float)evalNum(widthExpr, context) : 2.0f;
        Color color = Color.FromArgb(255, 255, 255, 255);
        if (colorExpr != null)
        {
            var rgb = SplitTokens(colorExpr);
            if (rgb.Count >= 3)
                color = Color.FromArgb(255, Math.Clamp(ToInt(eval(rgb[0], context)), 0, 255), Math.Clamp(ToInt(eval(rgb[1], context)), 0, 255), Math.Clamp(ToInt(eval(rgb[2], context)), 0, 255));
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

    private void drawText(string rest, ScriptContext context)
    {
        var (msgExpr, afterMsg) = SplitFirst(rest, " at ");
        if (afterMsg == null)
            throw new Exception("draw text needs 'at <pos>'");

        string rem = afterMsg;

        double life = 0;
        var (beforeDur, durPart) = SplitFirst(rem, " for ");
        if (durPart != null)
        {
            rem = beforeDur;
            life = evalDuration(durPart.Trim(), context);
        }

        string? colorExpr = null;
        var (beforeColor, colorPart) = SplitFirst(rem, " color ");
        if (colorPart != null)
        {
            rem = beforeColor;
            colorExpr = colorPart;
        }

        string? sizeExpr = null;
        var (posPart, sizePart) = SplitFirst(rem, " size ");
        if (sizePart != null)
        {
            rem = posPart;
            sizeExpr = sizePart;
        }

        string msg = Str(eval(msgExpr, context));
        var pos = ToVec(eval(rem, context));

        float size = sizeExpr != null ? (float)evalNum(sizeExpr, context) : 42.0f;
        Color color = Color.FromArgb(255, 255, 255, 255);
        if (colorExpr != null)
        {
            var rgb = SplitTokens(colorExpr);
            if (rgb.Count >= 3)
                color = Color.FromArgb(255, Math.Clamp(ToInt(eval(rgb[0], context)), 0, 255), Math.Clamp(ToInt(eval(rgb[1], context)), 0, 255), Math.Clamp(ToInt(eval(rgb[2], context)), 0, 255));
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
        context.Binds["last spawned"] = text;

        if (life > 0)
            AddTimer((float)life, () => { if (text.IsValid) text.Remove(); });
    }
}
