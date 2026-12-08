using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Events;
using CounterStrikeSharp.API.Modules.Memory;
using CounterStrikeSharp.API.Modules.Menu;
using CounterStrikeSharp.API.Modules.Utils;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;
using CounterStrikeSharp.API.Modules.Timers;
using System.Reflection;
using System.Text.Json;
using CsTimer = CounterStrikeSharp.API.Modules.Timers.Timer;

namespace CSkript;

public enum TriggerKind { Tick, Interval, Load, Command, Event, StartTouch }

public enum StmtKind { Leaf, If, ElseIf, Else, Loop, NextFrame, After, Timer }

public enum Flow { Normal, Continue, Stop }

public sealed class Stmt
{
    public StmtKind Kind = StmtKind.Leaf;
    public string Text = "";
    public List<Stmt> Children = new();
    public int Line;
}

public sealed class Trigger
{
    public TriggerKind Kind;
    public List<Stmt> Body = new();
    public int Line;
    public string Source = "";
    public string Name = "";
    public double Interval;
}

public sealed class MenuOption
{
    public string Display = "";
    public List<Stmt> Body = new();
}

public sealed class MenuDef
{
    public string Name = "";
    public string Title = "";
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
    public bool DamageCancelled;
    public Flow Flow = Flow.Normal;
    public int Depth;
}

public partial class CSkript : BasePlugin
{
    public override string ModuleName => "CSkript";
    public override string ModuleVersion => "1.0.0";
    public override string ModuleAuthor => "Marz";
    public override string ModuleDescription => "A Skript-style scripting engine for CounterStrikeSharp.";

    private string scriptsDir => Path.Combine(ModuleDirectory, "scripts");
    private string varsPath => Path.Combine(ModuleDirectory, "variables.json");

    private readonly List<Trigger> tickTriggers = new();
    private readonly List<Trigger> intervalTriggers = new();
    private readonly List<Trigger> loadTriggers = new();
    private readonly List<Trigger> startTouchTriggers = new();
    private readonly Dictionary<string, List<Trigger>> eventTriggers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Trigger> commandTriggers = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> registeredCommands = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MenuDef> menuDefs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CsTimer> namedTimers = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, object?> globals = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, object?> mem = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> options = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> registryNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<nint, RegistryEntry>> registries = new(StringComparer.OrdinalIgnoreCase);
    public static readonly Dictionary<int, (string Weapon, bool InAir)> PendingFakeKills = new();

    private readonly Random rng = new();
    private bool varsDirty;
    private volatile bool reloadPending;

    private static readonly MemoryFunctionVoid<nint, nint, nint, nint> StartTouchDispatcher =
        new(OperatingSystem.IsLinux()
            ? "55 48 89 E5 41 57 41 56 4C 8D 7D ? 49 89 D6 41 55 49 89 CD 41 54 49 89 FC 4C 89 FF 53 48 89 F3 48 83 EC 28"
            : "48 89 5C 24 ? 48 89 74 24 ? 48 89 7C 24 ? 41 56 48 83 EC 40 48 8B F1 4C 8B F2 49 8B 49");

    private bool hooked;

    public override void Load(bool hotReload)
    {
        Console.WriteLine($"[{ModuleName}] engaged.");

        Directory.CreateDirectory(scriptsDir);
        loadVariables();
        loadScripts();

        RegisterListener<Listeners.OnTick>(onGameTick);

        foreach (var name in eventTriggers.Keys)
        {
            if (!EventTypeByName.TryGetValue(name, out var type))
                continue;
            var mode = name == "player death" ? HookMode.Pre : HookMode.Post;
            try
            {
                typeof(CSkript).GetMethod(nameof(registerGeneric), BindingFlags.NonPublic | BindingFlags.Instance)!
                    .MakeGenericMethod(type).Invoke(this, new object[] { mode });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[{ModuleName}] failed to hook event '{name}': {ex.Message}");
            }
        }

        registerListeners();

        if (startTouchTriggers.Count > 0 && !hooked)
        {
            StartTouchDispatcher.Hook(onStartTouchDispatcher, HookMode.Pre);
            hooked = true;
        }

        foreach (var trigger in intervalTriggers)
        {
            var captured = trigger;
            AddTimer((float)captured.Interval, () => runTrigger(captured, new ScriptContext()), TimerFlags.REPEAT);
        }

        foreach (var name in commandTriggers.Keys.ToList())
            registerScriptCommand(name);

        foreach (var trigger in loadTriggers)
            runTrigger(trigger, new ScriptContext());

        AddCommand("css_cskreload", "Reloads all CSkript files", (player, info) =>
        {
            int count = reloadAll();
            info.ReplyToCommand($"[{ModuleName}] reloaded {count} trigger(s).");
        });

        AddCommand("css_cskript", "CSkript control panel", (player, info) =>
        {
            if (player == null || !player.IsValid)
            {
                info.ReplyToCommand($"[{ModuleName}] {scriptFileCount()} script(s), {allTriggers().Count()} trigger(s) loaded.");
                return;
            }
            if (!AdminManager.PlayerHasPermissions(player, "@css/root"))
            {
                player.PrintToChat($" {ChatColors.Red}[{ModuleName}]{ChatColors.White} you need @css/root for that.");
                return;
            }
            openControlPanel(player);
        });

        AddTimer(10.0f, () => { if (varsDirty) saveVariables(); }, TimerFlags.REPEAT);
        AddTimer(1.0f, () => { if (reloadPending) { reloadPending = false; reloadAll(); } }, TimerFlags.REPEAT);

        setupWatcher();
    }

    public override void Unload(bool hotReload)
    {
        saveVariables();

        if (hooked)
        {
            StartTouchDispatcher.Unhook(onStartTouchDispatcher, HookMode.Pre);
            hooked = false;
        }

        foreach (var timer in namedTimers.Values)
            timer.Kill();
        namedTimers.Clear();

        tickTriggers.Clear();
        intervalTriggers.Clear();
        loadTriggers.Clear();
        startTouchTriggers.Clear();
        eventTriggers.Clear();
        commandTriggers.Clear();
        menuDefs.Clear();
        mem.Clear();
        globals.Clear();
        registries.Clear();
        registryNames.Clear();
        PendingFakeKills.Clear();
    }

    public static readonly Dictionary<string, Type> EventTypeByName = buildEventTypeMap();

    public static readonly Dictionary<string, string> EventAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        { "death", "player death" }, { "hurt", "player hurt" }, { "damage", "player hurt" },
        { "spawn", "player spawn" }, { "connect", "player connect full" }, { "join", "player connect full" },
        { "disconnect", "player disconnect" }, { "leave", "player disconnect" }, { "quit", "player disconnect" },
        { "jump", "player jump" }, { "blind", "player blind" }, { "freeze end", "round freeze end" },
        { "player chat", "chat" }
    };

    public static readonly HashSet<string> ListenerNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "map start", "map end", "client connected", "client disconnect", "client put in server",
        "client authorized", "client voice", "hostname changed", "entity created", "entity spawned",
        "entity deleted", "chat", "buttons changed", "take damage", "player take damage"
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
        RegisterEventHandler<T>(onScriptEvent<T>, mode);
    }

    private HookResult onScriptEvent<T>(T e, GameEventInfo info) where T : GameEvent
    {
        string key = spacedLower(typeof(T).Name.Substring("Event".Length));
        if (eventTriggers.TryGetValue(key, out var list))
            foreach (var trigger in list)
                runTrigger(trigger, buildEventCtx(e));
        return HookResult.Continue;
    }

    private ScriptContext buildEventCtx(GameEvent e)
    {
        var ctx = new ScriptContext();
        if (e is EventPlayerDeath death) ctx.Death = death;
        if (e is EventPlayerHurt hurt) ctx.Hurt = hurt;

        foreach (var prop in e.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            object? val;
            try { val = prop.GetValue(e); } catch { continue; }

            if (prop.Name == "Userid")
            {
                ctx.Player = val as CCSPlayerController;
                ctx.Binds["player"] = val;
                ctx.Binds["victim"] = val;
                continue;
            }
            if (prop.Name == "Attacker") { ctx.Binds["attacker"] = val; continue; }

            string key = spacedLower(prop.Name);
            if (val is CCSPlayerController pc) ctx.Binds[key] = pc;
            else if (val is bool b) ctx.Binds[key] = b;
            else if (val is string s) ctx.Binds[key] = s;
            else if (val is int or uint or long or ulong or byte or sbyte or short or ushort or float or double) ctx.Binds[key] = Convert.ToDouble(val);
        }
        return ctx;
    }

    private void runListener(string name, Action<ScriptContext>? fill = null)
    {
        if (!eventTriggers.TryGetValue(name, out var list))
            return;
        foreach (var trigger in list)
        {
            var ctx = new ScriptContext();
            fill?.Invoke(ctx);
            runTrigger(trigger, ctx);
        }
    }

    private void bindSlot(ScriptContext ctx, int slot)
    {
        var p = Utilities.GetPlayerFromSlot(slot);
        ctx.Player = p;
        ctx.Binds["player"] = p;
        ctx.Binds["slot"] = (double)slot;
    }

    private static void bindEntity(ScriptContext ctx, CEntityInstance? entity)
    {
        ctx.Binds["entity"] = entity != null ? new CBaseEntity(entity.Handle) : null;
    }

    private void registerListeners()
    {
        if (eventTriggers.ContainsKey("map start"))
            RegisterListener<Listeners.OnMapStart>(map => runListener("map start", c => c.Binds["map name"] = map));
        if (eventTriggers.ContainsKey("map end"))
            RegisterListener<Listeners.OnMapEnd>(() => runListener("map end"));
        if (eventTriggers.ContainsKey("client connected"))
            RegisterListener<Listeners.OnClientConnected>(slot => runListener("client connected", c => bindSlot(c, slot)));
        if (eventTriggers.ContainsKey("client disconnect"))
            RegisterListener<Listeners.OnClientDisconnect>(slot => runListener("client disconnect", c => bindSlot(c, slot)));
        if (eventTriggers.ContainsKey("client put in server"))
            RegisterListener<Listeners.OnClientPutInServer>(slot => runListener("client put in server", c => bindSlot(c, slot)));
        if (eventTriggers.ContainsKey("client authorized"))
            RegisterListener<Listeners.OnClientAuthorized>((slot, steam) => runListener("client authorized", c => { bindSlot(c, slot); c.Binds["steamid"] = steam.SteamId64.ToString(); }));
        if (eventTriggers.ContainsKey("client voice"))
            RegisterListener<Listeners.OnClientVoice>(slot => runListener("client voice", c => bindSlot(c, slot)));
        if (eventTriggers.ContainsKey("hostname changed"))
            RegisterListener<Listeners.OnHostNameChanged>(h => runListener("hostname changed", c => c.Binds["hostname"] = h));
        if (eventTriggers.ContainsKey("entity created"))
            RegisterListener<Listeners.OnEntityCreated>(ent => runListener("entity created", c => bindEntity(c, ent)));
        if (eventTriggers.ContainsKey("entity spawned"))
            RegisterListener<Listeners.OnEntitySpawned>(ent => runListener("entity spawned", c => bindEntity(c, ent)));
        if (eventTriggers.ContainsKey("entity deleted"))
            RegisterListener<Listeners.OnEntityDeleted>(ent => runListener("entity deleted", c => bindEntity(c, ent)));
        if (eventTriggers.ContainsKey("chat"))
            RegisterListener<Listeners.OnPlayerChat>((player, message, teamChat) => runListener("chat", c => { c.Player = player; c.Binds["player"] = player; c.Binds["message"] = message; c.Binds["team chat"] = teamChat; }));
        if (eventTriggers.ContainsKey("buttons changed"))
            RegisterListener<Listeners.OnPlayerButtonsChanged>((player, pressed, released) => runListener("buttons changed", c => { c.Player = player; c.Binds["player"] = player; c.Binds["pressed"] = (double)(ulong)pressed; c.Binds["released"] = (double)(ulong)released; }));
        if (eventTriggers.ContainsKey("player take damage"))
            RegisterListener<Listeners.OnPlayerTakeDamagePre>((pawn, info) => runDamage("player take damage", pawn, null, info));
        if (eventTriggers.ContainsKey("take damage"))
            RegisterListener<Listeners.OnEntityTakeDamagePre>((entity, info) => runDamage("take damage", null, entity, info));
    }

    private HookResult runDamage(string name, CCSPlayerPawn? pawn, CBaseEntity? entity, CTakeDamageInfo info)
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
            var ctx = new ScriptContext { DamageInfo = info, Player = victim };
            ctx.Binds["player"] = victimObj;
            ctx.Binds["victim"] = victimObj;
            ctx.Binds["attacker"] = (object?)attacker ?? attackerEnt;
            ctx.Binds["damage"] = (double)info.Damage;
            runTrigger(trigger, ctx);
            if (ctx.DamageCancelled)
            {
                info.Damage = 0f;
                result = HookResult.Handled;
            }
        }
        return result;
    }

    private int reloadAll()
    {
        int count = loadScripts();
        foreach (var name in commandTriggers.Keys.ToList())
            registerScriptCommand(name);
        return count;
    }

    private int scriptFileCount()
    {
        return Directory.Exists(scriptsDir) ? Directory.GetFiles(scriptsDir, "*.cskript", SearchOption.AllDirectories).Length : 0;
    }

    private IEnumerable<Trigger> allTriggers()
    {
        foreach (var t in tickTriggers) yield return t;
        foreach (var t in intervalTriggers) yield return t;
        foreach (var t in loadTriggers) yield return t;
        foreach (var t in startTouchTriggers) yield return t;
        foreach (var list in eventTriggers.Values)
            foreach (var t in list) yield return t;
        foreach (var t in commandTriggers.Values) yield return t;
    }

    private void openControlPanel(CCSPlayerController player)
    {
        var menu = new CenterHtmlMenu($"<font color='#66ccff'>{ModuleName}</font> <font color='#888888'>v{ModuleVersion}</font>", this);
        menu.AddMenuOption($"View loaded scripts ({scriptFileCount()} files, {allTriggers().Count()} triggers)", (p, o) => showLoadedScripts(p), false);
        menu.AddMenuOption("Reload all scripts", (p, o) =>
        {
            int count = reloadAll();
            p.PrintToChat($" {ChatColors.Green}[{ModuleName}]{ChatColors.White} reloaded everything -> {ChatColors.Green}{count}{ChatColors.White} trigger(s)");
        }, false);
        menu.AddMenuOption("Reload one script", (p, o) => openReloadMenu(p), false);
        MenuManager.OpenCenterHtmlMenu(this, player, menu);
    }

    private void showLoadedScripts(CCSPlayerController player)
    {
        var counts = allTriggers().GroupBy(t => t.Source).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        player.PrintToChat($" {ChatColors.LightBlue}[{ModuleName}]{ChatColors.White} loaded scripts:");
        if (!Directory.Exists(scriptsDir))
            return;
        foreach (var file in Directory.GetFiles(scriptsDir, "*.cskript", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(file);
            int c = counts.TryGetValue(name, out var n) ? n : 0;
            player.PrintToChat($"   {ChatColors.Gold}{name} {ChatColors.Grey}- {ChatColors.Green}{c}{ChatColors.Grey} trigger(s)");
        }
    }

    private void openReloadMenu(CCSPlayerController player)
    {
        var menu = new CenterHtmlMenu("<font color='#66ccff'>Reload a script</font>", this);
        if (Directory.Exists(scriptsDir))
            foreach (var file in Directory.GetFiles(scriptsDir, "*.cskript", SearchOption.AllDirectories))
            {
                string name = Path.GetFileName(file);
                menu.AddMenuOption(name, (p, o) =>
                {
                    int count = reloadAll();
                    p.PrintToChat($" {ChatColors.Green}[{ModuleName}]{ChatColors.White} reloaded {ChatColors.Gold}{name}{ChatColors.White} -> {ChatColors.Green}{count}{ChatColors.White} trigger(s)");
                }, false);
            }
        MenuManager.OpenCenterHtmlMenu(this, player, menu);
    }

    private void registerScriptCommand(string name)
    {
        if (!registeredCommands.Add(name))
            return;

        AddCommand(name, $"CSkript command {name}", (player, info) =>
        {
            if (!commandTriggers.TryGetValue(name, out var trigger))
                return;

            var ctx = new ScriptContext { Player = player, Command = info };
            ctx.Binds["sender"] = player;
            ctx.Binds["arg-count"] = (double)info.ArgCount;
            ctx.Binds["arg-string"] = info.ArgString.Trim();
            runTrigger(trigger, ctx);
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
            Console.WriteLine($"[{ModuleName}] failed to load variables: {ex.Message}");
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
            Console.WriteLine($"[{ModuleName}] failed to save variables: {ex.Message}");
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
        foreach (var trigger in tickTriggers)
            runTrigger(trigger, new ScriptContext());
    }

    private HookResult onStartTouchDispatcher(DynamicHook hook)
    {
        var ent1 = hook.GetParam<nint>(0);
        var ent2 = hook.GetParam<nint>(1);

        foreach (var trigger in startTouchTriggers)
        {
            var ctx = new ScriptContext();
            ctx.Binds["entity 1"] = ent1;
            ctx.Binds["entity 2"] = ent2;
            runTrigger(trigger, ctx);
        }

        return HookResult.Continue;
    }

    private void setupWatcher()
    {
        try
        {
            var watcher = new FileSystemWatcher(scriptsDir, "*.cskript")
            {
                IncludeSubdirectories = true,
                EnableRaisingEvents = true,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size
            };
            watcher.Changed += (s, e) => reloadPending = true;
            watcher.Created += (s, e) => reloadPending = true;
            watcher.Deleted += (s, e) => reloadPending = true;
            watcher.Renamed += (s, e) => reloadPending = true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[{ModuleName}] file watcher unavailable: {ex.Message}");
        }
    }
}
