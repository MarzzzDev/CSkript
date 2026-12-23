using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Cvars;
using CounterStrikeSharp.API.Modules.Events;
using CounterStrikeSharp.API.Modules.Memory;
using CounterStrikeSharp.API.Modules.Menu;
using CounterStrikeSharp.API.Modules.Utils;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API.Modules.UserMessages;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using CsTimer = CounterStrikeSharp.API.Modules.Timers.Timer;

namespace CSkript;

public enum TriggerKind { Tick, Interval, Load, Unload, Command, Event, PreEvent, StartTouch, Function, CommandListener, EntityOutput, CustomEvent }

public enum StmtKind { Leaf, If, ElseIf, Else, Loop, While, NextFrame, NextWorldUpdate, RunOnTick, After, Timer }

public enum Flow { Normal, Continue, Break, Stop }

public sealed class Stmt
{
    public StmtKind Kind = StmtKind.Leaf;
    public string Text = "";
    public string Verb = "";
    public string Rest = "";
    public ExprNode? Cond;
    public double Delay;
    public List<Stmt> Children = new();
    public List<Stmt>? ElseBranches;
    public int Line;
}

public sealed class Trigger
{
    public TriggerKind Kind;
    public List<Stmt> Body = new();
    public int Line;
    public string Source = "";
    public string Name = "";
    public string SecondaryName = "";
    public List<string>? Aliases;
    public double Interval;
}

public sealed class MenuOption
{
    public string Display = "";
    public List<Stmt> Body = new();
    public string? CallbackFunc;
    public List<object?>? CallbackArgs;
}

public sealed class MenuDef
{
    public string Name = "";
    public string Title = "";
    public string Source = "";
    public List<MenuOption> Options = new();
}

public sealed class ScriptContext
{
    public Dictionary<string, object?> Locals = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, object?> Binds = new(StringComparer.OrdinalIgnoreCase);
    public CCSPlayerController? Player;
    public EventPlayerDeath? Death;
    public EventPlayerHurt? Hurt;
    public CommandInfo? Command;
    public CTakeDamageInfo? DamageInfo;
    public ResourceManifest? Manifest;
    public string Source = "";
    public bool DamageCancelled;
    public bool ChatCancelled;
    public bool EventCancelled;
    public bool DontBroadcast;
    public bool CommandCancelled;
    public bool OutputCancelled;
    public object? ReturnValue;
    public Flow Flow = Flow.Normal;
    public int Depth;
}

public partial class CSkript : BasePlugin
{
    public override string ModuleName => "CSkript";
    public override string ModuleVersion => "3.0.0";
    public override string ModuleAuthor => "Marz";
    public override string ModuleDescription => "A Skript-style scripting engine for CounterStrikeSharp.";

    private string scriptsDir => Path.Combine(ModuleDirectory, "scripts");
    private string varsPath => Path.Combine(ModuleDirectory, "variables.json");

    private readonly List<Trigger> tickTriggers = new();
    private readonly List<Trigger> intervalTriggers = new();
    private readonly List<Trigger> loadTriggers = new();
    private readonly List<Trigger> unloadTriggers = new();
    private readonly List<Trigger> startTouchTriggers = new();
    private readonly Dictionary<string, List<Trigger>> eventTriggers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Trigger>> preEventTriggers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Trigger>> commandListenerTriggers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Trigger>> entityOutputTriggers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Trigger>> customEventTriggers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Trigger> commandTriggers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Trigger> functionTriggers = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> registeredCommands = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> hookedEvents = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> hookedPreEvents = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> hookedListeners = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> hookedCommandListeners = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> hookedEntityOutputs = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<CsTimer> intervalTimers = new();
    private readonly Dictionary<string, MenuDef> menuDefs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CsTimer> namedTimers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> cooldowns = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<ulong> gaggedPlayers = new();
    private readonly Dictionary<string, (long ticks, long calls)> perfStats = new(StringComparer.OrdinalIgnoreCase);
    private bool perfEnabled;

    private readonly Dictionary<string, object?> globals = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, object?> mem = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> options = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, string>> fileOptions = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> registryNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<nint, RegistryEntry>> registries = new(StringComparer.OrdinalIgnoreCase);
    public static readonly Dictionary<int, (string Weapon, bool InAir)> PendingFakeKills = new();

    private readonly Random rng = new();
    private readonly ScriptContext tickContext = new();
    private readonly Dictionary<Type, (PropertyInfo prop, string key)[]> eventPropsCache = new();
    private CCSGameRulesProxy? cachedGameRules;
    private FileSystemWatcher? scriptWatcher;
    private bool varsDirty;
    private volatile bool reloadPending;

    // kinda cheesy hard-coding it here JUST for the knife throwing but it  is useful and ill figure smth  else out soon
    // 12/22/26 mfw i lie
    private static readonly MemoryFunctionVoid<nint, nint, nint, nint> StartTouchDispatcher =
        new(OperatingSystem.IsLinux()
            ? "55 48 89 E5 41 57 41 56 4C 8D 7D ? 49 89 D6 41 55 49 89 CD 41 54 49 89 FC 4C 89 FF 53 48 89 F3 48 83 EC 28"
            : "48 89 5C 24 ? 48 89 74 24 ? 48 89 7C 24 ? 41 56 48 83 EC 40 48 8B F1 4C 8B F2 49 8B 49");

    private bool hooked;

    public override void Load(bool hotReload)
    {
        Console.WriteLine($"CSkript engaged.");

        Directory.CreateDirectory(scriptsDir);
        loadVariables();
        loadAllGamedata();
        loadScripts();

        RegisterListener<Listeners.OnTick>(onGameTick);
        RegisterListener<Listeners.CheckTransmit>(onCheckTransmit);
        RegisterListener<Listeners.OnMapStart>(_ =>
        {
            cachedGameRules = null;
            clearAllGlows();
            clearAllVisibility();
        });
        RegisterListener<Listeners.OnClientDisconnect>(slot =>
        {
            removeEntityGlowBySlot(slot);
            hiddenPlayers.Remove(slot);
            globalGlowViewers.Remove(slot);
        });

        AddCommandListener("say", onSayCommand, HookMode.Pre);
        AddCommandListener("say_team", onSayCommand, HookMode.Pre);

        syncHooks(true);

        AddCommand("css_cskreload", "Reloads all CSkript files", (player, info) =>
        {
            int count = reloadAll();
            info.ReplyToCommand($"CSkript reloaded {count} trigger(s).");
        });

        AddCommand("css_cskdump", "Print compiled CSkript output for a script file", (player, info) =>
        {
            if (player != null && player.IsValid && !AdminManager.PlayerHasPermissions(player, "@css/root"))
                return;
            string name = info.ArgString.Trim();
            if (name.Length == 0)
            {
                info.ReplyToCommand("usage: css_cskdump <filename>");
                return;
            }
            string? match = activeScriptFiles().Concat(disabledScriptFiles())
                .FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));
            if (match == null)
            {
                info.ReplyToCommand($"file not found: {name}");
                return;
            }
            string compiled = LangFrontend.Preprocess(match, File.ReadAllText(match));
            info.ReplyToCommand(compiled);
        });

        AddCommand("css_cskperf", "Toggle or view CSkript profiler", (player, info) =>
        {
            if (player != null && player.IsValid && !AdminManager.PlayerHasPermissions(player, "@css/root"))
                return;
            string arg = info.ArgString.Trim().ToLower();
            if (arg == "on")
            {
                perfEnabled = true;
                perfStats.Clear();
                info.ReplyToCommand("CSkript profiler enabled.");
                return;
            }
            if (arg == "off")
            {
                perfEnabled = false;
                info.ReplyToCommand("CSkript profiler disabled.");
                return;
            }
            if (arg == "reset")
            {
                perfStats.Clear();
                info.ReplyToCommand("CSkript profiler reset.");
                return;
            }
            if (!perfEnabled && perfStats.Count == 0)
            {
                perfEnabled = true;
                info.ReplyToCommand("CSkript profiler enabled. Run css_cskperf again to view stats.");
                return;
            }
            double freq = Stopwatch.Frequency / 1000.0;
            info.ReplyToCommand($"CSkript profiler ({(perfEnabled ? "ON" : "OFF")}):");
            foreach (var kv in perfStats.OrderByDescending(x => x.Value.ticks).Take(12))
            {
                double totalMs = kv.Value.ticks / freq;
                double avgUs = kv.Value.calls > 0 ? (totalMs * 1000.0) / kv.Value.calls : 0;
                info.ReplyToCommand($"  {kv.Key}: {totalMs:0.2}ms total ({kv.Value.calls} calls, {avgUs:0.1}us avg)");
            }
        });

        AddCommand("css_cskript", "CSkript control panel", (player, info) =>
        {
            if (player == null || !player.IsValid)
            {
                info.ReplyToCommand($"CSkript v{ModuleVersion}: {scriptFileCount()} active, {disabledFileCount()} disabled, {allTriggers().Count()} trigger(s), {functionTriggers.Count} function(s).");
                return;
            }
            if (!AdminManager.PlayerHasPermissions(player, "@css/root"))
            {
                player.PrintToChat($" {ChatColors.Red}CSkript{ChatColors.White} you need @css/root for that.");
                return;
            }
            openControlPanel(player);
        });

        AddTimer(10.0f, () =>
        {
            if (varsDirty)
                saveVariables();
        }, TimerFlags.REPEAT);

        AddTimer(1.0f, () =>
        {
            if (reloadPending)
            {
                reloadPending = false;
                reloadAll();
            }
        }, TimerFlags.REPEAT);

        setupWatcher();
    }

    public override void Unload(bool hotReload)
    {
        runUnloadTriggers();
        clearAllGlows();
        clearAllVisibility();
        saveVariables();

        if (hooked)
        {
            StartTouchDispatcher.Unhook(onStartTouchDispatcher, HookMode.Pre);
            hooked = false;
        }

        foreach (var timer in namedTimers.Values)
            timer.Kill();
        namedTimers.Clear();
        foreach (var timer in intervalTimers)
            timer.Kill();
        intervalTimers.Clear();
        cooldowns.Clear();
        hookedEvents.Clear();
        hookedPreEvents.Clear();
        hookedListeners.Clear();
        hookedCommandListeners.Clear();
        hookedEntityOutputs.Clear();
        fileOptions.Clear();

        tickTriggers.Clear();
        intervalTriggers.Clear();
        loadTriggers.Clear();
        unloadTriggers.Clear();
        startTouchTriggers.Clear();
        eventTriggers.Clear();
        preEventTriggers.Clear();
        commandListenerTriggers.Clear();
        entityOutputTriggers.Clear();
        customEventTriggers.Clear();
        commandTriggers.Clear();
        functionTriggers.Clear();
        menuDefs.Clear();
        gaggedPlayers.Clear();
        mem.Clear();
        globals.Clear();
        registries.Clear();
        registryNames.Clear();
        PendingFakeKills.Clear();
        exprCache.Clear();
        templateCache.Clear();
        perfStats.Clear();
        cachedGameRules = null;
        scriptWatcher?.Dispose();
        scriptWatcher = null;
    }

    private void runUnloadTriggers()
    {
        foreach (var trigger in unloadTriggers)
            runTrigger(trigger, new ScriptContext());
    }

    private HookResult onSayCommand(CCSPlayerController? player, CommandInfo info)
    {
        if (player == null || !player.IsValid)
            return HookResult.Continue;

        if (gaggedPlayers.Contains(player.SteamID))
            return HookResult.Handled;

        if (eventTriggers.TryGetValue("chat", out var list))
        {
            string msg = info.ArgString.Trim().Trim('"');
            bool teamChat = info.GetArg(0).Equals("say_team", StringComparison.OrdinalIgnoreCase);
            bool cancelled = false;
            foreach (var trigger in list)
            {
                var context = new ScriptContext { Player = player, Command = info };
                context.Binds["player"] = player;
                context.Binds["message"] = msg;
                context.Binds["team chat"] = teamChat;
                runTrigger(trigger, context);
                if (context.ChatCancelled)
                    cancelled = true;
            }
            if (cancelled)
                return HookResult.Handled;
        }

        return HookResult.Continue;
    }

    public static readonly Dictionary<string, Type> EventTypeByName = buildEventTypeMap();

    public static readonly Dictionary<string, string> EventAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        { "death", "player death" }, { "hurt", "player hurt" }, { "damage", "player hurt" },
        { "spawn", "player spawn" }, { "connect", "player connect full" }, { "join", "player connect full" },
        { "disconnect", "player disconnect" }, { "leave", "player disconnect" }, { "quit", "player disconnect" },
        { "jump", "player jump" }, { "blind", "player blind" }, { "freeze end", "round freeze end" },
        { "player chat", "chat" }, { "precache", "server precache resources" },
        { "convar changed", "con var changed" }, { "cvar changed", "con var changed" }
    };

    public static readonly HashSet<string> ListenerNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "map start", "map end",
        "client connected", "client disconnect", "client disconnect post",
        "client put in server", "client authorized", "client voice",
        "hostname changed",
        "entity created", "entity spawned", "entity deleted", "entity parent changed",
        "chat", "buttons changed", "player use",
        "take damage", "player take damage",
        "take damage post", "player take damage post",
        "server pre entity think", "server post entity think",
        "server pre world update", "server hibernation update",
        "server precache resources", "server pre fatal shutdown",
        "update when not in game", "con var changed",
        "game server steam api activated", "game server steam api deactivated",
        "metamod all plugins loaded"
    };

    private static Dictionary<string, Type> buildEventTypeMap()
    {
        var map = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in typeof(GameEvent).Assembly.GetTypes())
            if (t.Namespace == "CounterStrikeSharp.API.Core" && t.Name.StartsWith("Event") && !t.IsAbstract && t.IsSubclassOf(typeof(GameEvent)))
                map[spacedLower(t.Name.Substring("Event".Length))] = t;
        return map;
    }

    public static string spacedLower(string pascal)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < pascal.Length; i++)
        {
            char c = pascal[i];
            if (i > 0 && char.IsUpper(c) && (char.IsLower(pascal[i - 1]) || (i + 1 < pascal.Length && char.IsLower(pascal[i + 1]))))
                sb.Append(' ');
            sb.Append(char.ToLower(c));
        }
        return sb.ToString();
    }

    private void registerGeneric<T>(HookMode mode) where T : GameEvent
    {
        if (mode == HookMode.Pre)
            RegisterEventHandler<T>(onScriptPreEvent<T>, HookMode.Pre);
        else
            RegisterEventHandler<T>(onScriptEvent<T>, HookMode.Post);
    }

    private HookResult onScriptEvent<T>(T e, GameEventInfo info) where T : GameEvent
    {
        string key = spacedLower(typeof(T).Name.Substring("Event".Length));
        if (eventTriggers.TryGetValue(key, out var list))
            foreach (var trigger in list)
                runTrigger(trigger, buildEventcontext(e));
        return HookResult.Continue;
    }

    private HookResult onScriptPreEvent<T>(T e, GameEventInfo info) where T : GameEvent
    {
        string key = spacedLower(typeof(T).Name.Substring("Event".Length));
        bool cancelled = false;
        bool noBroadcast = false;
        if (preEventTriggers.TryGetValue(key, out var preList))
        {
            foreach (var trigger in preList)
            {
                var ctx = buildEventcontext(e);
                runTrigger(trigger, ctx);
                if (ctx.EventCancelled) cancelled = true;
                if (ctx.DontBroadcast) noBroadcast = true;
            }
        }
        if (key == "player death" && eventTriggers.TryGetValue(key, out var deathList))
        {
            foreach (var trigger in deathList)
            {
                var ctx = buildEventcontext(e);
                runTrigger(trigger, ctx);
                if (ctx.EventCancelled) cancelled = true;
                if (ctx.DontBroadcast) noBroadcast = true;
            }
        }
        if (noBroadcast || cancelled)
            info.DontBroadcast = true;
        return cancelled ? HookResult.Handled : HookResult.Continue;
    }

    private (PropertyInfo prop, string key)[] getEventProps(Type type)
    {
        if (eventPropsCache.TryGetValue(type, out var cached))
            return cached;

        var raw = type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        var built = new (PropertyInfo prop, string key)[raw.Length];
        for (int i = 0; i < raw.Length; i++)
            built[i] = (raw[i], spacedLower(raw[i].Name));
        eventPropsCache[type] = built;
        return built;
    }

    private ScriptContext buildEventcontext(GameEvent e)
    {
        var context = new ScriptContext();
        if (e is EventPlayerDeath death) context.Death = death;
        if (e is EventPlayerHurt hurt) context.Hurt = hurt;

        var props = getEventProps(e.GetType());
        for (int i = 0; i < props.Length; i++)
        {
            var (prop, key) = props[i];
            object? val;
            try
            {
                val = prop.GetValue(e);
            }
            catch
            {
                continue;
            }

            if (prop.Name == "Userid")
            {
                context.Player = val as CCSPlayerController;
                context.Binds["player"] = val;
                context.Binds["victim"] = val;
                continue;
            }
            if (prop.Name == "Attacker")
            {
                context.Binds["attacker"] = val;
                continue;
            }

            if (val is CCSPlayerController pc) context.Binds[key] = pc;
            else if (val is bool b) context.Binds[key] = b;
            else if (val is string s) context.Binds[key] = s;
            else if (val is int or uint or long or ulong or byte or sbyte or short or ushort or float or double) context.Binds[key] = Convert.ToDouble(val);
        }
        return context;
    }

    private void runListener(string name, Action<ScriptContext>? fill = null)
    {
        if (!eventTriggers.TryGetValue(name, out var list))
            return;
        foreach (var trigger in list)
        {
            var context = new ScriptContext();
            fill?.Invoke(context);
            runTrigger(trigger, context);
        }
    }

    private void bindSlot(ScriptContext context, int slot)
    {
        var p = Utilities.GetPlayerFromSlot(slot);
        context.Player = p;
        context.Binds["player"] = p;
        context.Binds["slot"] = (double)slot;
    }

    private static void bindEntity(ScriptContext context, CEntityInstance? entity)
    {
        context.Binds["entity"] = entity != null ? new CBaseEntity(entity.Handle) : null;
    }

    private void syncHooks(bool runLoads)
    {
        foreach (var name in eventTriggers.Keys)
        {
            if (!EventTypeByName.TryGetValue(name, out var type))
                continue;
            if (name == "player death")
            {
                if (!hookedPreEvents.Add(name)) continue;
                try
                {
                    typeof(CSkript).GetMethod(nameof(registerGeneric), BindingFlags.NonPublic | BindingFlags.Instance)!
                        .MakeGenericMethod(type).Invoke(this, new object[] { HookMode.Pre });
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"CSkript failed to hook event '{name}': {ex.Message}");
                }
                continue;
            }
            if (!hookedEvents.Add(name))
                continue;
            try
            {
                typeof(CSkript).GetMethod(nameof(registerGeneric), BindingFlags.NonPublic | BindingFlags.Instance)!
                    .MakeGenericMethod(type).Invoke(this, new object[] { HookMode.Post });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"CSkript failed to hook event '{name}': {ex.Message}");
            }
        }

        foreach (var name in preEventTriggers.Keys)
        {
            if (!EventTypeByName.TryGetValue(name, out var type) || !hookedPreEvents.Add(name))
                continue;
            try
            {
                typeof(CSkript).GetMethod(nameof(registerGeneric), BindingFlags.NonPublic | BindingFlags.Instance)!
                    .MakeGenericMethod(type).Invoke(this, new object[] { HookMode.Pre });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"CSkript failed to hook pre-event '{name}': {ex.Message}");
            }
        }

        foreach (var cmdName in commandListenerTriggers.Keys)
        {
            if (!hookedCommandListeners.Add(cmdName))
                continue;
            string captured = cmdName;
            AddCommandListener(captured, (player, info) =>
            {
                if (!commandListenerTriggers.TryGetValue(captured, out var list))
                    return HookResult.Continue;
                bool cancelled = false;
                foreach (var trigger in list)
                {
                    var ctx = new ScriptContext { Player = player, Command = info };
                    ctx.Binds["player"] = player;
                    ctx.Binds["sender"] = player;
                    ctx.Binds["command"] = captured;
                    ctx.Binds["arg-count"] = (double)info.ArgCount;
                    ctx.Binds["arg-string"] = info.ArgString.Trim();
                    runTrigger(trigger, ctx);
                    if (ctx.CommandCancelled)
                        cancelled = true;
                }
                return cancelled ? HookResult.Handled : HookResult.Continue;
            }, HookMode.Pre);
        }

        foreach (var key in entityOutputTriggers.Keys)
        {
            if (!hookedEntityOutputs.Add(key))
                continue;
            int sep = key.IndexOf('|');
            if (sep <= 0) continue;
            string cls = key.Substring(0, sep);
            string output = key.Substring(sep + 1);
            string capturedKey = key;
            HookEntityOutput(cls, output, (CEntityIOOutput io, string name, CEntityInstance activator, CEntityInstance caller, CVariant value, float delay) =>
            {
                if (!entityOutputTriggers.TryGetValue(capturedKey, out var list))
                    return HookResult.Continue;
                bool cancelled = false;
                object? actObj = activator != null && activator.IsValid ? new CBaseEntity(activator.Handle) : null;
                if (actObj is CBaseEntity actEnt && actEnt.IsPlayerPawn())
                    actObj = actEnt.As<CCSPlayerPawn>().Controller.Value?.As<CCSPlayerController>() ?? (object)actEnt;
                object? callObj = caller != null && caller.IsValid ? new CBaseEntity(caller.Handle) : null;
                foreach (var trigger in list)
                {
                    var ctx = new ScriptContext { Player = actObj as CCSPlayerController };
                    ctx.Binds["player"] = actObj;
                    ctx.Binds["activator"] = actObj;
                    ctx.Binds["caller"] = callObj;
                    ctx.Binds["entity"] = callObj;
                    ctx.Binds["output"] = name;
                    ctx.Binds["delay"] = (double)delay;
                    runTrigger(trigger, ctx);
                    if (ctx.OutputCancelled)
                        cancelled = true;
                }
                return cancelled ? HookResult.Handled : HookResult.Continue;
            });
        }

        registerListeners();

        if (startTouchTriggers.Count > 0 && !hooked)
        {
            StartTouchDispatcher.Hook(onStartTouchDispatcher, HookMode.Pre);
            hooked = true;
        }

        foreach (var timer in intervalTimers)
            timer.Kill();
        intervalTimers.Clear();

        foreach (var trigger in intervalTriggers)
        {
            var captured = trigger;
            intervalTimers.Add(AddTimer((float)captured.Interval, () => runTrigger(captured, new ScriptContext()), TimerFlags.REPEAT));
        }

        foreach (var name in commandTriggers.Keys.ToList())
            registerScriptCommand(name);

        if (runLoads)
            foreach (var trigger in loadTriggers)
                runTrigger(trigger, new ScriptContext());
    }

    private bool hookOnce(string name) => eventTriggers.ContainsKey(name) && hookedListeners.Add(name);

    private void registerListeners()
    {
        if (hookOnce("map start"))
            RegisterListener<Listeners.OnMapStart>(map => runListener("map start", c => c.Binds["map name"] = map));
        if (hookOnce("map end"))
            RegisterListener<Listeners.OnMapEnd>(() => runListener("map end"));
        if (hookOnce("client connected"))
            RegisterListener<Listeners.OnClientConnected>(slot => runListener("client connected", c => bindSlot(c, slot)));
        if (hookOnce("client disconnect"))
            RegisterListener<Listeners.OnClientDisconnect>(slot => runListener("client disconnect", c => bindSlot(c, slot)));
        if (hookOnce("client disconnect post"))
            RegisterListener<Listeners.OnClientDisconnectPost>(slot => runListener("client disconnect post", c => bindSlot(c, slot)));
        if (hookOnce("client put in server"))
            RegisterListener<Listeners.OnClientPutInServer>(slot => runListener("client put in server", c => bindSlot(c, slot)));
        if (hookOnce("client authorized"))
            RegisterListener<Listeners.OnClientAuthorized>((slot, steam) => runListener("client authorized", c =>
            {
                bindSlot(c, slot);
                c.Binds["steamid"] = steam.SteamId64.ToString();
            }));
        if (hookOnce("client voice"))
            RegisterListener<Listeners.OnClientVoice>(slot => runListener("client voice", c => bindSlot(c, slot)));
        if (hookOnce("hostname changed"))
            RegisterListener<Listeners.OnHostNameChanged>(h => runListener("hostname changed", c => c.Binds["hostname"] = h));
        if (hookOnce("entity created"))
            RegisterListener<Listeners.OnEntityCreated>(ent => runListener("entity created", c => bindEntity(c, ent)));
        if (hookOnce("entity spawned"))
            RegisterListener<Listeners.OnEntitySpawned>(ent => runListener("entity spawned", c => bindEntity(c, ent)));
        if (hookOnce("entity deleted"))
            RegisterListener<Listeners.OnEntityDeleted>(ent => runListener("entity deleted", c => bindEntity(c, ent)));
        if (hookOnce("entity parent changed"))
            RegisterListener<Listeners.OnEntityParentChanged>((ent, parent) => runListener("entity parent changed", c =>
            {
                bindEntity(c, ent);
                c.Binds["parent"] = parent != null ? new CBaseEntity(parent.Handle) : null;
            }));
        if ((eventTriggers.ContainsKey("buttons changed") || eventTriggers.ContainsKey("player use")) && hookedListeners.Add("buttons changed"))
            RegisterListener<Listeners.OnPlayerButtonsChanged>((player, pressed, released) =>
            {
                runListener("buttons changed", c =>
                {
                    c.Player = player;
                    c.Binds["player"] = player;
                    c.Binds["pressed"] = (double)(ulong)pressed;
                    c.Binds["released"] = (double)(ulong)released;
                });
                if ((pressed & PlayerButtons.Use) != 0 && eventTriggers.ContainsKey("player use"))
                {
                    object? hitTarget = null;
                    var hit = aimTraceOf(player, 160f)?.HitEntity();
                    if (hit != null)
                    {
                        var ent = new CBaseEntity(hit.Handle);
                        hitTarget = ent.IsValid && ent.IsPlayerPawn()
                            ? (object?)ent.As<CCSPlayerPawn>().Controller.Value?.As<CCSPlayerController>()
                            : ent;
                    }
                    runListener("player use", c =>
                    {
                        c.Player = player;
                        c.Binds["player"] = player;
                        c.Binds["target"] = hitTarget;
                    });
                }
            });
        if (hookOnce("player take damage"))
            RegisterListener<Listeners.OnPlayerTakeDamagePre>((pawn, info) => runDamage("player take damage", pawn, null, info, true));
        if (hookOnce("take damage"))
            RegisterListener<Listeners.OnEntityTakeDamagePre>((entity, info) => runDamage("take damage", null, entity, info, true));
        if (hookOnce("player take damage post"))
            RegisterListener<Listeners.OnPlayerTakeDamagePost>((pawn, info, res) => runDamage("player take damage post", pawn, null, info, false));
        if (hookOnce("take damage post"))
            RegisterListener<Listeners.OnEntityTakeDamagePost>((entity, info, res) => runDamage("take damage post", null, entity, info, false));
        if (hookOnce("server pre entity think"))
            RegisterListener<Listeners.OnServerPreEntityThink>(() => runListener("server pre entity think"));
        if (hookOnce("server post entity think"))
            RegisterListener<Listeners.OnServerPostEntityThink>(() => runListener("server post entity think"));
        if (hookOnce("server pre world update"))
            RegisterListener<Listeners.OnServerPreWorldUpdate>(simulating => runListener("server pre world update", c => c.Binds["simulating"] = simulating));
        if (hookOnce("server hibernation update"))
            RegisterListener<Listeners.OnServerHibernationUpdate>(hib => runListener("server hibernation update", c => c.Binds["hibernating"] = hib));
        if (hookOnce("server precache resources"))
            RegisterListener<Listeners.OnServerPrecacheResources>(manifest => runListener("server precache resources", c => c.Manifest = manifest));
        if (hookOnce("server pre fatal shutdown"))
            RegisterListener<Listeners.OnServerPreFatalShutdown>(() => runListener("server pre fatal shutdown"));
        if (hookOnce("update when not in game"))
            RegisterListener<Listeners.OnUpdateWhenNotInGame>(ft => runListener("update when not in game", c => c.Binds["frame time"] = (double)ft));
        if (hookOnce("con var changed"))
            RegisterListener<Listeners.OnConVarChanged>(cvar => runListener("con var changed", c =>
            {
                c.Binds["convar"] = cvar.Name;
                c.Binds["value"] = getConVarVal(cvar.Name);
            }));
        if (hookOnce("game server steam api activated"))
            RegisterListener<Listeners.OnGameServerSteamAPIActivated>(() => runListener("game server steam api activated"));
        if (hookOnce("game server steam api deactivated"))
            RegisterListener<Listeners.OnGameServerSteamAPIDeactivated>(() => runListener("game server steam api deactivated"));
        if (hookOnce("metamod all plugins loaded"))
            RegisterListener<Listeners.OnMetamodAllPluginsLoaded>(() => runListener("metamod all plugins loaded"));
        if (hookOnce("custom hud clicked"))
            RegisterListener<Listeners.OnCustomHudClicked>((player, layout, buttonId) => runListener("custom hud clicked", c =>
            {
                c.Player = player;
                c.Binds["player"] = player;
                c.Binds["layout"] = layout;
                c.Binds["entity"] = layout;
                c.Binds["button"] = buttonId;
                c.Binds["button id"] = buttonId;
            }));
        if (hookOnce("player audio"))
            HookUserMessage(208, onSoundUserMessage, HookMode.Pre);
    }

    private HookResult onSoundUserMessage(UserMessage um)
    {
        if (!eventTriggers.TryGetValue("player audio", out var list) || list.Count == 0)
            return HookResult.Continue;

        int entIdx = um.ReadInt("source_entity_index");
        if (entIdx <= 0) return HookResult.Continue;

        var ent = Utilities.GetEntityFromIndex<CBaseEntity>(entIdx);
        if (ent == null || !ent.IsValid) return HookResult.Continue;

        CCSPlayerController? player = null;
        if (ent.DesignerName == "player")
        {
            var pawn = new CCSPlayerPawn(ent.Handle);
            if (pawn.OriginalController.IsValid) player = pawn.OriginalController.Value;
        }
        else if (ent.OwnerEntity.IsValid && ent.OwnerEntity.Value != null)
        {
            var owner = ent.OwnerEntity.Value;
            if (owner.DesignerName == "player")
            {
                var pawn = new CCSPlayerPawn(owner.Handle);
                if (pawn.OriginalController.IsValid) player = pawn.OriginalController.Value;
            }
        }

        if (player == null || !player.IsValid) return HookResult.Continue;

        uint hash = um.ReadUInt("soundevent_hash");
        var result = HookResult.Continue;
        foreach (var trig in list)
        {
            var ctx = new ScriptContext { Source = trig.Source, Player = player };
            ctx.Binds["player"] = player;
            ctx.Binds["entity"] = ent;
            ctx.Binds["sound hash"] = (double)hash;
            ctx.Binds["entity index"] = (double)entIdx;
            runBlock(trig.Body, ctx);
            if (ctx.EventCancelled) result = HookResult.Stop;
        }
        return result;
    }

    private HookResult runDamage(string name, CCSPlayerPawn? pawn, CBaseEntity? entity, CTakeDamageInfo info, bool allowCancel)
    {
        if (!eventTriggers.TryGetValue(name, out var list))
            return HookResult.Continue;

        var result = HookResult.Continue;
        var victim = pawn?.Controller.Value?.As<CCSPlayerController>();
        object? victimObj = (object?)victim ?? pawn ?? entity;

        var attackerEnt = info.Attacker.Value;
        CCSPlayerController? attacker = null;
        if (attackerEnt != null && attackerEnt.IsValid && attackerEnt.IsPlayerPawn())
            attacker = attackerEnt.As<CCSPlayerPawn>().Controller.Value?.As<CCSPlayerController>();

        foreach (var trigger in list)
        {
            var context = new ScriptContext { DamageInfo = info, Player = victim };
            context.Binds["player"] = victimObj;
            context.Binds["victim"] = victimObj;
            context.Binds["attacker"] = (object?)attacker ?? attackerEnt;
            context.Binds["damage"] = (double)info.Damage;
            runTrigger(trigger, context);
            if (allowCancel && context.DamageCancelled)
            {
                info.Damage = 0f;
                result = HookResult.Handled;
            }
        }
        return result;
    }

    private int reloadAll()
    {
        loadAllGamedata();
        int count = loadScripts();
        syncHooks(true);
        return count;
    }

    private static bool isScriptFile(string path)
    {
        foreach (var ext in LangFrontend.Extensions)
            if (path.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private static bool isDisabledScriptFile(string path)
    {
        foreach (var ext in LangFrontend.Extensions)
            if (path.EndsWith(ext + ".disabled", StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private IEnumerable<string> activeScriptFiles()
    {
        if (!Directory.Exists(scriptsDir))
            yield break;
        foreach (var file in Directory.EnumerateFiles(scriptsDir, "*", SearchOption.AllDirectories))
            if (isScriptFile(file))
                yield return file;
    }

    private IEnumerable<string> disabledScriptFiles()
    {
        if (!Directory.Exists(scriptsDir))
            yield break;
        foreach (var file in Directory.EnumerateFiles(scriptsDir, "*.disabled", SearchOption.AllDirectories))
            if (isDisabledScriptFile(file))
                yield return file;
    }

    private int scriptFileCount() => activeScriptFiles().Count();
    private int disabledFileCount() => disabledScriptFiles().Count();

    private IEnumerable<Trigger> allTriggers()
    {
        foreach (var t in tickTriggers) yield return t;
        foreach (var t in intervalTriggers) yield return t;
        foreach (var t in loadTriggers) yield return t;
        foreach (var t in unloadTriggers) yield return t;
        foreach (var t in startTouchTriggers) yield return t;
        foreach (var list in eventTriggers.Values)
            foreach (var t in list) yield return t;
        foreach (var list in preEventTriggers.Values)
            foreach (var t in list) yield return t;
        foreach (var list in commandListenerTriggers.Values)
            foreach (var t in list) yield return t;
        foreach (var list in entityOutputTriggers.Values)
            foreach (var t in list) yield return t;
        foreach (var list in customEventTriggers.Values)
            foreach (var t in list) yield return t;
        foreach (var t in commandTriggers.Values) yield return t;
        foreach (var t in functionTriggers.Values) yield return t;
    }

    private void openControlPanel(CCSPlayerController player)
    {
        var menu = new CenterHtmlMenu($"<font color='#66ccff'>CSkript</font> <font color='#888888'>v{ModuleVersion}</font>", this);
        menu.AddMenuOption($"View scripts ({scriptFileCount()} active, {disabledFileCount()} disabled)", (p, o) => showLoadedScripts(p), false);
        menu.AddMenuOption("Reload all scripts", (p, o) =>
        {
            int count = reloadAll();
            p.PrintToChat($" {ChatColors.Green}[CSkript]{ChatColors.White} reloaded everything -> {ChatColors.Green}{count}{ChatColors.White} trigger(s)");
        }, false);
        menu.AddMenuOption("Reload one script", (p, o) => openReloadMenu(p), false);
        menu.AddMenuOption("Enable / Disable scripts", (p, o) => openToggleMenu(p), false);
        MenuManager.OpenCenterHtmlMenu(this, player, menu);
    }

    private void showLoadedScripts(CCSPlayerController player)
    {
        var counts = allTriggers().GroupBy(t => t.Source).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        player.PrintToChat($" {ChatColors.LightBlue}[CSkript]{ChatColors.White} scripts:");
        if (!Directory.Exists(scriptsDir))
            return;
        foreach (var file in activeScriptFiles())
        {
            string name = Path.GetFileName(file);
            int c = counts.TryGetValue(name, out var n) ? n : 0;
            player.PrintToChat($"   {ChatColors.Gold}{name} {ChatColors.Grey}- {ChatColors.Green}{c}{ChatColors.Grey} trigger(s)");
        }
        foreach (var file in disabledScriptFiles())
        {
            string name = Path.GetFileName(file);
            player.PrintToChat($"   {ChatColors.Grey}{name} (disabled)");
        }
    }

    private void openReloadMenu(CCSPlayerController player)
    {
        var menu = new CenterHtmlMenu("<font color='#66ccff'>Reload a script</font>", this);
        foreach (var file in activeScriptFiles())
        {
            string name = Path.GetFileName(file);
            menu.AddMenuOption(name, (p, o) =>
            {
                int count = reloadAll();
                p.PrintToChat($" {ChatColors.Green}[CSkript]{ChatColors.White} reloaded {ChatColors.Gold}{name}{ChatColors.White} -> {ChatColors.Green}{count}{ChatColors.White} trigger(s)");
            }, false);
        }
        MenuManager.OpenCenterHtmlMenu(this, player, menu);
    }

    private void openToggleMenu(CCSPlayerController player)
    {
        var menu = new CenterHtmlMenu("<font color='#66ccff'>Enable / Disable scripts</font>", this);
        foreach (var file in activeScriptFiles())
        {
            string path = file;
            string name = Path.GetFileName(file);
            menu.AddMenuOption($"[ON] {name}", (p, o) =>
            {
                try
                {
                    File.Move(path, path + ".disabled");
                    int count = reloadAll();
                    p.PrintToChat($" {ChatColors.Red}[CSkript]{ChatColors.White} disabled {ChatColors.Gold}{name}{ChatColors.White} -> {ChatColors.Green}{count}{ChatColors.White} trigger(s)");
                }
                catch (Exception ex)
                {
                    p.PrintToChat($" {ChatColors.Red}[CSkript]{ChatColors.White} failed: {ex.Message}");
                }
            }, false);
        }
        foreach (var file in disabledScriptFiles())
        {
            string path = file;
            string name = Path.GetFileName(file);
            menu.AddMenuOption($"[OFF] {name}", (p, o) =>
            {
                try
                {
                    string enabledPath = path.Substring(0, path.Length - ".disabled".Length);
                    File.Move(path, enabledPath);
                    int count = reloadAll();
                    p.PrintToChat($" {ChatColors.Green}[CSkript]{ChatColors.White} enabled {ChatColors.Gold}{Path.GetFileName(enabledPath)}{ChatColors.White} -> {ChatColors.Green}{count}{ChatColors.White} trigger(s)");
                }
                catch (Exception ex)
                {
                    p.PrintToChat($" {ChatColors.Red}[CSkript]{ChatColors.White} failed: {ex.Message}");
                }
            }, false);
        }
        MenuManager.OpenCenterHtmlMenu(this, player, menu);
    }

    private void registerScriptCommand(string name)
    {
        if (!registeredCommands.Add(name))
            return;

        string cmd = name.StartsWith("css_", StringComparison.OrdinalIgnoreCase) ? name : "css_" + name;
        AddCommand(cmd, $"CSkript command {name}", (player, info) =>
        {
            if (!commandTriggers.TryGetValue(name, out var trigger))
                return;

            var context = new ScriptContext { Player = player, Command = info };
            context.Binds["sender"] = player;
            context.Binds["arg-count"] = (double)info.ArgCount;
            context.Binds["arg-string"] = info.ArgString.Trim();
            runTrigger(trigger, context);
        });
    }

    private void loadVariables()
    {
        if (!File.Exists(varsPath))
            return;

        try
        {
            string json = File.ReadAllText(varsPath);
            var loaded = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json);
            if (loaded != null)
                foreach (var kvp in loaded)
                    globals[kvp.Key] = fromJson(kvp.Value);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"CSkript failed to load variables: {ex.Message}");
        }
    }

    private void saveVariables()
    {
        try
        {
            var save = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in globals)
                if (kv.Value is string or bool or double or float or int or long)
                    save[kv.Key] = kv.Value;

            string json = JsonSerializer.Serialize(save, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(varsPath, json);
            varsDirty = false;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"CSkript failed to save variables: {ex.Message}");
        }
    }

    private static object? fromJson(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Number: return e.GetDouble();
            case JsonValueKind.String: return e.GetString();
            case JsonValueKind.True: return true;
            case JsonValueKind.False: return false;
            default: return null;
        }
    }

    private void onGameTick()
    {
        for (int i = 0; i < tickTriggers.Count; i++)
        {
            tickContext.Locals.Clear();
            tickContext.Binds.Clear();
            tickContext.Player = null;
            tickContext.Death = null;
            tickContext.Hurt = null;
            tickContext.Command = null;
            tickContext.DamageInfo = null;
            tickContext.Manifest = null;
            tickContext.DamageCancelled = false;
            tickContext.ChatCancelled = false;
            tickContext.EventCancelled = false;
            tickContext.DontBroadcast = false;
            tickContext.CommandCancelled = false;
            tickContext.OutputCancelled = false;
            tickContext.ReturnValue = null;
            tickContext.Flow = Flow.Normal;
            tickContext.Depth = 0;
            runTrigger(tickTriggers[i], tickContext);
        }
    }

    private HookResult onStartTouchDispatcher(DynamicHook hook)
    {
        var ent1 = hook.GetParam<nint>(0);
        var ent2 = hook.GetParam<nint>(1);

        foreach (var trigger in startTouchTriggers)
        {
            var context = new ScriptContext();
            context.Binds["entity 1"] = ent1;
            context.Binds["entity 2"] = ent2;
            runTrigger(trigger, context);
        }

        return HookResult.Continue;
    }

    private static bool isWatchedScript(string? path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        return isScriptFile(path) || isDisabledScriptFile(path);
    }

    private void setupWatcher()
    {
        try
        {
            scriptWatcher?.Dispose();
            scriptWatcher = new FileSystemWatcher(scriptsDir, "*")
            {
                IncludeSubdirectories = true,
                EnableRaisingEvents = true,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size
            };
            scriptWatcher.Changed += (s, e) => { if (isScriptFile(e.FullPath)) reloadPending = true; };
            scriptWatcher.Created += (s, e) => { if (isScriptFile(e.FullPath)) reloadPending = true; };
            scriptWatcher.Deleted += (s, e) => { if (isScriptFile(e.FullPath)) reloadPending = true; };
            scriptWatcher.Renamed += (s, e) => { if (isWatchedScript(e.FullPath) || isWatchedScript(e.OldFullPath)) reloadPending = true; };
        }
        catch (Exception ex)
        {
            Console.WriteLine($"CSkript file watcher unavailable: {ex.Message}");
        }
    }
}
