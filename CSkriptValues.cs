using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Memory;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;
using CounterStrikeSharp.API.Modules.Utils;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using VectorCS = CounterStrikeSharp.API.Modules.Utils.Vector;

namespace CSkript;

public sealed class ListView
{
    public readonly Dictionary<string, object?> Store;
    public readonly string Prefix;

    public ListView(Dictionary<string, object?> store, string prefix)
    {
        Store = store;
        Prefix = prefix;
    }

    public List<(string index, object? value)> Entries()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<(string, object?)>();
        foreach (var kv in Store)
        {
            if (!kv.Key.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
                continue;
            string rest = kv.Key.Substring(Prefix.Length);
            int sep = rest.IndexOf("::", StringComparison.Ordinal);
            string idx = sep < 0 ? rest : rest.Substring(0, sep);
            if (!seen.Add(idx))
                continue;
            Store.TryGetValue(Prefix + idx, out var v);
            list.Add((idx, v));
        }
        list.Sort((a, b) =>
        {
            bool ai = int.TryParse(a.Item1, out int x);
            bool bi = int.TryParse(b.Item1, out int y);
            if (ai && bi) return x.CompareTo(y);
            if (ai) return -1;
            if (bi) return 1;
            return string.CompareOrdinal(a.Item1, b.Item1);
        });
        return list;
    }

    public int Count => Entries().Count;
}

public sealed class RegistryEntry
{
    public nint Handle;
    public readonly Dictionary<string, object?> Fields = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class RegistryCollection
{
    public readonly List<RegistryEntry> Items;
    public RegistryCollection(List<RegistryEntry> items) { Items = items; }
    public int Count => Items.Count;
}

public struct Ang
{
    public float P, Y, R;
    public Ang(float p, float y, float r) { P = p; Y = y; R = r; }
}

public partial class CSkript
{
    public object? eval(string expr, ScriptContext ctx) => new Expr(this, ctx, expr).Run();
    private string evalStr(string expr, ScriptContext ctx) => Str(eval(expr, ctx));
    private double evalNum(string expr, ScriptContext ctx) => Num(eval(expr, ctx));
    private bool evalBool(string expr, ScriptContext ctx) => Bool(eval(expr, ctx));

    public string expand(string s, ScriptContext ctx)
    {
        if (s.IndexOf('%') < 0 && s.IndexOf('{') < 0)
            return s;

        var sb = new StringBuilder();
        int i = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (c == '%')
            {
                if (i + 1 < s.Length && s[i + 1] == '%') { sb.Append('%'); i += 2; continue; }
                int end = i + 1;
                while (end < s.Length && s[end] != '%') end++;
                if (end >= s.Length) { sb.Append(c); i++; continue; }
                string inner = s.Substring(i + 1, end - i - 1);
                try { sb.Append(Str(new Expr(this, ctx, inner).Run())); } catch { sb.Append("<err>"); }
                i = end + 1;
                continue;
            }
            if (c == '{')
            {
                int depth = 1, end = i + 1;
                while (end < s.Length && depth > 0)
                {
                    if (s[end] == '{') depth++;
                    else if (s[end] == '}') { depth--; if (depth == 0) break; }
                    end++;
                }
                if (end >= s.Length) { sb.Append(c); i++; continue; }
                string inner = s.Substring(i, end - i + 1);
                try { sb.Append(Str(new Expr(this, ctx, inner).Run())); } catch { sb.Append("<err>"); }
                i = end + 1;
                continue;
            }
            sb.Append(c);
            i++;
        }
        return sb.ToString();
    }

    public static string Str(object? v)
    {
        switch (v)
        {
            case null: return "";
            case bool b: return b ? "true" : "false";
            case double d: return FormatNumber(d);
            case float f: return FormatNumber(f);
            case int n: return n.ToString(CultureInfo.InvariantCulture);
            case nint h: return ((long)h).ToString(CultureInfo.InvariantCulture);
            case CCSPlayerController p: return p.IsValid ? p.PlayerName : "";
            case Vector3 vec: return $"{vec.X:0.##} {vec.Y:0.##} {vec.Z:0.##}";
            case string s: return s;
            default: return v.ToString() ?? "";
        }
    }

    private static string FormatNumber(double d)
    {
        if (!double.IsInfinity(d) && !double.IsNaN(d) && Math.Abs(d - Math.Round(d)) < 1e-9)
            return ((long)Math.Round(d)).ToString(CultureInfo.InvariantCulture);
        return d.ToString("0.###", CultureInfo.InvariantCulture);
    }

    public static double Num(object? v)
    {
        switch (v)
        {
            case null: return 0;
            case double d: return d;
            case float f: return f;
            case int n: return n;
            case bool b: return b ? 1 : 0;
            case nint h: return h;
            case string s: return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double x) ? x : 0;
            default: return 0;
        }
    }

    public static bool Bool(object? v)
    {
        switch (v)
        {
            case null: return false;
            case bool b: return b;
            case double d: return d != 0;
            case string s: return s.Length > 0 && !s.Equals("false", StringComparison.OrdinalIgnoreCase) && s != "0";
            case CCSPlayerController p: return p.IsValid;
            case ListView lv: return lv.Count > 0;
            case RegistryCollection rc: return rc.Count > 0;
            default: return true;
        }
    }

    public static int SizeOfVal(object? v)
    {
        if (v is ListView lv) return lv.Count;
        if (v is RegistryCollection rc) return rc.Count;
        if (v is string s) return s.Length;
        return 0;
    }

    private static int ToInt(object? v) => (int)Math.Round(Num(v));

    private static nint ToHandle(object? v)
    {
        if (v is nint h) return h;
        if (v is RegistryEntry e) return e.Handle;
        if (v is string s && long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l)) return (nint)l;
        return (nint)(long)Math.Round(Num(v));
    }

    private static Vector3 ToVec(object? v)
    {
        if (v is Vector3 vec) return vec;
        return Vector3.Zero;
    }

    private CBasePlayerWeapon? toWeapon(object? v)
    {
        if (v is CBasePlayerWeapon w) return w;
        if (v is RegistryEntry e && e.Handle != nint.Zero) return new CBasePlayerWeapon(e.Handle);
        if (v is CBaseEntity be) return new CBasePlayerWeapon(be.Handle);
        if (v is nint h && h != nint.Zero) return new CBasePlayerWeapon(h);
        return null;
    }

    private CCSPlayerController? toController(object? v)
    {
        if (v is CCSPlayerController c) return c;
        if (v is CCSPlayerPawn pw && pw.Controller.Value != null) return pw.Controller.Value.As<CCSPlayerController>();
        return null;
    }

    private VectorCS? toTeleportVector(string? expr, ScriptContext ctx)
    {
        if (expr == null) return null;
        string trimmed = expr.Trim();
        if (trimmed.ToLower() == "null") return null;
        object? value = eval(trimmed, ctx);
        if (value == null) return null;
        Vector3 v = ToVec(value);
        return new VectorCS(v.X, v.Y, v.Z);
    }

    private QAngle? toTeleportAngle(string? expr, ScriptContext ctx)
    {
        if (expr == null) return null;
        string trimmed = expr.Trim();
        if (trimmed.ToLower() == "null") return null;
        object? value = eval(trimmed, ctx);
        if (value is Ang a) return new QAngle(a.P, a.Y, a.R);
        return null;
    }

    private string varKey(string braceText, ScriptContext ctx)
    {
        string inner = braceText.Trim();
        if (inner.StartsWith("{")) inner = inner.Substring(1);
        if (inner.EndsWith("}")) inner = inner.Substring(0, inner.Length - 1);
        return expand(inner, ctx);
    }

    private Dictionary<string, object?> storeFor(string key, ScriptContext ctx)
    {
        if (key.StartsWith("_")) return ctx.Locals;
        if (key.StartsWith("-")) return mem;
        return globals;
    }

    private void markDirty(string key)
    {
        if (!key.StartsWith("_") && !key.StartsWith("-"))
            varsDirty = true;
    }

    public object? getVar(string key, ScriptContext ctx)
    {
        if (key.StartsWith("@"))
            return resolveOption(key.Substring(1));
        var store = storeFor(key, ctx);
        if (key.EndsWith("::*"))
            return new ListView(store, key.Substring(0, key.Length - 1));
        return store.TryGetValue(key, out var v) ? v : null;
    }

    private void setVar(string key, object? value, ScriptContext ctx)
    {
        storeFor(key, ctx)[key] = value;
        markDirty(key);
    }

    private void removeVar(string key, ScriptContext ctx)
    {
        var store = storeFor(key, ctx);
        if (key.EndsWith("::*"))
        {
            string prefix = key.Substring(0, key.Length - 1);
            var toRemove = store.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var k in toRemove) store.Remove(k);
        }
        else store.Remove(key);
        markDirty(key);
    }

    private object? resolveOption(string name)
    {
        if (!options.TryGetValue(name, out var raw))
            return null;
        raw = raw.Trim();
        if (raw.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
        if (raw.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
        if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double num)) return num;
        return raw.Trim('"');
    }

    public bool isRegistry(string name) => registryNames.Contains(name);

    public RegistryEntry? registryGet(string name, nint handle)
    {
        return registries.TryGetValue(name, out var map) && map.TryGetValue(handle, out var entry) ? entry : null;
    }

    public RegistryCollection registryAll(string name)
    {
        if (registries.TryGetValue(name, out var map))
            return new RegistryCollection(map.Values.ToList());
        return new RegistryCollection(new List<RegistryEntry>());
    }

    private void registryRegister(string name, RegistryEntry entry)
    {
        if (!registries.TryGetValue(name, out var map))
        {
            map = new Dictionary<nint, RegistryEntry>();
            registries[name] = map;
        }
        registryNames.Add(name);
        map[entry.Handle] = entry;
    }

    private void registryRemove(string name, nint handle)
    {
        if (registries.TryGetValue(name, out var map))
            map.Remove(handle);
    }

    public static string Singularize(string phrase)
    {
        string p = phrase.Trim().ToLower();
        int space = p.LastIndexOf(' ');
        string head = space < 0 ? "" : p.Substring(0, space + 1);
        string last = space < 0 ? p : p.Substring(space + 1);

        if (last.EndsWith("ves")) last = last.Substring(0, last.Length - 3) + "fe";
        else if (last.EndsWith("ies")) last = last.Substring(0, last.Length - 3) + "y";
        else if (last.EndsWith("ses") || last.EndsWith("xes") || last.EndsWith("zes") || last.EndsWith("ches") || last.EndsWith("shes")) last = last.Substring(0, last.Length - 2);
        else if (last.EndsWith("s") && !last.EndsWith("ss")) last = last.Substring(0, last.Length - 1);

        return head + last;
    }

    private static string LastWord(string phrase)
    {
        int space = phrase.LastIndexOf(' ');
        return space < 0 ? phrase : phrase.Substring(space + 1);
    }

    public bool pendingExists(int uid) => PendingFakeKills.ContainsKey(uid);
    public string pendingWeapon(int uid) => PendingFakeKills.TryGetValue(uid, out var v) ? v.Weapon : "";
    public bool pendingInAir(int uid) => PendingFakeKills.TryGetValue(uid, out var v) && v.InAir;

    public TraceResult? rayTrace(Vector3 a, Vector3 b)
    {
        var options = new TraceOptions { InteractsWith = Contents.Solid };
        return Trace.TraceEndShape(new VectorCS(a.X, a.Y, a.Z), new VectorCS(b.X, b.Y, b.Z), null, options);
    }

    public double randomDouble(double min, double max) => min + rng.NextDouble() * (max - min);
    public double randomInt(double min, double max) => rng.Next((int)Math.Round(min), (int)Math.Round(max) + 1);
    public int playerCount() => Utilities.GetPlayers().Count(p => p.IsValid);
    public string mapName() => Server.MapName;
    public int maxPlayers() => Server.MaxPlayers;

    public object? getPropertyChain(object? target, List<string> words)
    {
        object? cur = target;
        int idx = 0;
        while (idx < words.Count && cur != null)
        {
            if (cur is RegistryEntry entry)
            {
                object? val = ResolveRegistryField(entry, words, idx, out int taken);
                if (taken == 0) return null;
                cur = val;
                idx += taken;
                continue;
            }

            string two = idx + 1 < words.Count ? words[idx] + " " + words[idx + 1] : "";
            if (two.Length > 0 && IsKnownProperty(two))
            {
                cur = getPropertyOne(cur, two);
                idx += 2;
            }
            else
            {
                cur = getPropertyOne(cur, words[idx]);
                idx += 1;
            }
        }
        return cur;
    }

    private static object? ResolveRegistryField(RegistryEntry entry, List<string> words, int idx, out int taken)
    {
        for (int len = Math.Min(3, words.Count - idx); len >= 1; len--)
        {
            string key = string.Join(" ", words.GetRange(idx, len));
            if (entry.Fields.TryGetValue(key, out var val))
            {
                taken = len;
                return val;
            }
        }
        taken = 0;
        return null;
    }

    private static bool IsKnownProperty(string name)
    {
        switch (name)
        {
            case "eye angles": case "view offset": case "active weapon":
            case "designer name": case "move type": case "max health":
            case "hit point": case "end pos": return true;
            default: return false;
        }
    }

    private object? getPropertyOne(object? target, string name)
    {
        if (target is CCSPlayerController p)
        {
            var pawn = p.PlayerPawn?.Value;
            switch (name)
            {
                case "slot": return (double)p.Slot;
                case "name": return p.PlayerName;
                case "userid": return p.UserId.HasValue ? (double)p.UserId.Value : null;
                case "steamid": return p.SteamID.ToString();
                case "team": return (double)p.TeamNum;
                case "clan": return p.Clan;
                case "ping": return (double)p.Ping;
                case "score": return (double)p.Score;
                case "money": return p.InGameMoneyServices != null ? (double)p.InGameMoneyServices.Account : null;
                case "pawn": return pawn;
                case "controller": return p;
                case "active weapon": return pawn?.WeaponServices?.ActiveWeapon.Value;
                case "health": return pawn != null ? (double)pawn.Health : null;
                case "max health": return pawn != null ? (double)pawn.MaxHealth : null;
                case "armor": return pawn != null ? (double)pawn.ArmorValue : null;
                case "origin": return pawn?.AbsOrigin != null ? new Vector3(pawn.AbsOrigin.X, pawn.AbsOrigin.Y, pawn.AbsOrigin.Z) : (object?)null;
                case "velocity": return pawn?.AbsVelocity != null ? new Vector3(pawn.AbsVelocity.X, pawn.AbsVelocity.Y, pawn.AbsVelocity.Z) : (object?)null;
                default: return null;
            }
        }

        if (target is CCSPlayerPawn pw)
        {
            switch (name)
            {
                case "origin": return pw.AbsOrigin != null ? new Vector3(pw.AbsOrigin.X, pw.AbsOrigin.Y, pw.AbsOrigin.Z) : (object?)null;
                case "velocity": return pw.AbsVelocity != null ? new Vector3(pw.AbsVelocity.X, pw.AbsVelocity.Y, pw.AbsVelocity.Z) : (object?)null;
                case "view offset": return pw.ViewOffset != null ? new Vector3(pw.ViewOffset.X, pw.ViewOffset.Y, pw.ViewOffset.Z) : (object?)null;
                case "eye angles": return pw.EyeAngles != null ? new Ang(pw.EyeAngles.X, pw.EyeAngles.Y, pw.EyeAngles.Z) : (object?)null;
                case "rotation": return pw.AbsRotation != null ? new Ang(pw.AbsRotation.X, pw.AbsRotation.Y, pw.AbsRotation.Z) : (object?)null;
                case "controller": return pw.Controller.Value != null ? pw.Controller.Value.As<CCSPlayerController>() : null;
                case "health": return (double)pw.Health;
                case "max health": return (double)pw.MaxHealth;
                case "armor": return (double)pw.ArmorValue;
                case "move type": return pw.MoveType;
                default: return null;
            }
        }

        if (target is CBasePlayerWeapon w)
        {
            switch (name)
            {
                case "designer name": return w.DesignerName;
                case "handle": return w.Handle;
                case "origin": return w.AbsOrigin != null ? new Vector3(w.AbsOrigin.X, w.AbsOrigin.Y, w.AbsOrigin.Z) : (object?)null;
                case "move type": return w.MoveType;
                default: return null;
            }
        }

        if (target is CBaseEntity be)
        {
            switch (name)
            {
                case "designer name": return be.DesignerName;
                case "handle": return be.Handle;
                case "health": return (double)be.Health;
                case "team": return (double)be.TeamNum;
                case "origin": return be.AbsOrigin != null ? new Vector3(be.AbsOrigin.X, be.AbsOrigin.Y, be.AbsOrigin.Z) : (object?)null;
                case "velocity": return be.AbsVelocity != null ? new Vector3(be.AbsVelocity.X, be.AbsVelocity.Y, be.AbsVelocity.Z) : (object?)null;
                default: return null;
            }
        }

        if (target is Vector3 v)
        {
            switch (name)
            {
                case "x": return (double)v.X;
                case "y": return (double)v.Y;
                case "z": return (double)v.Z;
                case "length": return (double)v.Length();
                default: return null;
            }
        }

        if (target is Ang a)
        {
            switch (name)
            {
                case "pitch": return (double)a.P;
                case "yaw": return (double)a.Y;
                case "roll": return (double)a.R;
                default: return null;
            }
        }

        if (target is TraceResult tr)
        {
            switch (name)
            {
                case "hit": return tr.DidHit();
                case "fraction": return (double)tr.Fraction;
                case "end": case "end pos": return new Vector3(tr.EndPos.X, tr.EndPos.Y, tr.EndPos.Z);
                case "point": case "hit point": return new Vector3(tr.HitPoint.X, tr.HitPoint.Y, tr.HitPoint.Z);
                case "normal": return new Vector3(tr.Normal.X, tr.Normal.Y, tr.Normal.Z);
                case "entity": var he = tr.HitEntity(); return he != null ? new CBaseEntity(he.Handle) : null;
                default: return null;
            }
        }

        return null;
    }

    private void notifyChange(CBaseEntity entity, string className, string fieldName)
    {
        Server.NextFrame(() => Utilities.SetStateChanged(entity, className, fieldName, 0));
    }

    private void setProperty(object? target, string prop, object? value, ScriptContext ctx)
    {
        if (prop == "move type")
        {
            MoveType_t mt = value is MoveType_t m ? m : MoveType_t.MOVETYPE_FLY;
            var weapon = toWeapon(target);
            if (weapon != null) weapon.MoveType = mt;
            else if (target is CBaseEntity e) e.MoveType = mt;
            return;
        }

        var controller = target as CCSPlayerController;
        var pawn = controller?.PlayerPawn?.Value ?? target as CCSPlayerPawn;

        switch (prop)
        {
            case "health":
                if (pawn != null) { pawn.Health = (int)Math.Round(Num(value)); notifyChange(pawn, "CBaseEntity", "m_iHealth"); }
                return;
            case "max health": case "maxhealth":
                if (pawn != null) { pawn.MaxHealth = (int)Math.Round(Num(value)); notifyChange(pawn, "CBaseEntity", "m_iMaxHealth"); }
                return;
            case "armor":
                if (pawn is CCSPlayerPawn ap) { ap.ArmorValue = (int)Math.Round(Num(value)); notifyChange(ap, "CCSPlayerPawn", "m_ArmorValue"); }
                return;
            case "gravity":
                if (pawn != null) { pawn.GravityScale = (float)Num(value); notifyChange(pawn, "CBaseEntity", "m_flGravityScale"); }
                return;
            case "speed":
                if (pawn is CCSPlayerPawn sp) { sp.VelocityModifier = (float)Num(value); notifyChange(sp, "CCSPlayerPawn", "m_flVelocityModifier"); }
                return;
            case "velocity":
                if (pawn != null && value is Vector3 vv) pawn.Teleport(null, null, new VectorCS(vv.X, vv.Y, vv.Z));
                return;
            case "money":
                if (controller?.InGameMoneyServices != null) { controller.InGameMoneyServices.Account = (int)Math.Round(Num(value)); notifyChange(controller, "CCSPlayerController", "m_pInGameMoneyServices"); }
                return;
            case "team":
                if (controller != null) controller.SwitchTeam((CsTeam)(int)Math.Round(Num(value)));
                return;
        }

        throw new Exception($"cannot set property '{prop}'");
    }

    public bool isValidVal(object? v)
    {
        switch (v)
        {
            case null: return false;
            case CCSPlayerController p: return p.IsValid;
            case CCSPlayerPawn pw: return pw.IsValid;
            case CBasePlayerWeapon w: return w.IsValid;
            case CBaseEntity e: return e.IsValid;
            case RegistryEntry r: return r.Handle != nint.Zero && new CBasePlayerWeapon(r.Handle).IsValid;
            case nint h: return h != nint.Zero;
            default: return true;
        }
    }

    public static bool IsSetVal(object? v)
    {
        if (v == null) return false;
        if (v is nint h) return h != nint.Zero;
        if (v is ListView lv) return lv.Count > 0;
        if (v is RegistryCollection rc) return rc.Count > 0;
        return true;
    }

    private CCSGameRules? gameRules()
    {
        return Utilities.FindAllEntitiesByDesignerName<CCSGameRulesProxy>("cs_gamerules").FirstOrDefault()?.GameRules;
    }

    public bool gameBool(string which)
    {
        var gr = gameRules();
        if (gr == null) return true;
        switch (which)
        {
            case "freeze": return gr.FreezePeriod;
            case "warmup": return gr.WarmupPeriod;
            default: return gr.GamePaused;
        }
    }

    public double serverTime() => Server.CurrentTime;

    public double tickInterval() => Server.TickInterval;

    private static string? ColorCode(string name)
    {
        switch (name)
        {
            case "default": return ChatColors.Default.ToString();
            case "white": return ChatColors.White.ToString();
            case "darkred": return ChatColors.Darkred.ToString();
            case "green": return ChatColors.Green.ToString();
            case "lightyellow": return ChatColors.LightYellow.ToString();
            case "lightblue": return ChatColors.LightBlue.ToString();
            case "olive": return ChatColors.Olive.ToString();
            case "lime": return ChatColors.Lime.ToString();
            case "red": return ChatColors.Red.ToString();
            case "lightpurple": return ChatColors.LightPurple.ToString();
            case "purple": return ChatColors.Purple.ToString();
            case "grey": case "gray": return ChatColors.Grey.ToString();
            case "yellow": return ChatColors.Yellow.ToString();
            case "gold": return ChatColors.Gold.ToString();
            case "silver": return ChatColors.Silver.ToString();
            case "blue": return ChatColors.Blue.ToString();
            case "darkblue": return ChatColors.DarkBlue.ToString();
            case "bluegrey": return ChatColors.BlueGrey.ToString();
            case "magenta": return ChatColors.Magenta.ToString();
            case "lightred": return ChatColors.LightRed.ToString();
            case "orange": return ChatColors.Orange.ToString();
            default: return null;
        }
    }

    public bool playerHasPerm(object? player, string perm)
    {
        return player is CCSPlayerController p && p.IsValid && AdminManager.PlayerHasPermissions(p, perm);
    }

    public bool playerHolding(object? player, string button)
    {
        if (player is not CCSPlayerController p || !p.IsValid) return false;
        PlayerButtons flag;
        switch (button.ToLower())
        {
            case "attack": case "attack1": case "fire": flag = PlayerButtons.Attack; break;
            case "attack2": case "secondary": case "zoom": flag = PlayerButtons.Attack2; break;
            case "jump": flag = PlayerButtons.Jump; break;
            case "use": flag = PlayerButtons.Use; break;
            case "reload": flag = PlayerButtons.Reload; break;
            default: return false;
        }
        return (p.Buttons & flag) == flag;
    }

    public bool playerConnected(object? player)
    {
        return player is CCSPlayerController p && p.IsValid && p.Connected == PlayerConnectedState.Connected;
    }

    public bool playerDead(object? player)
    {
        return player is CCSPlayerController p && p.IsValid && !p.PawnIsAlive;
    }

    public bool playerBot(object? player)
    {
        return player is CCSPlayerController p && p.IsValid && p.IsBot;
    }

    private static int FindPossessive(string s)
    {
        int brace = 0, paren = 0;
        bool str = false;
        for (int i = 0; i + 1 < s.Length; i++)
        {
            char c = s[i];
            if (c == '"') str = !str;
            else if (!str && c == '{') brace++;
            else if (!str && c == '}') brace--;
            else if (!str && c == '(') paren++;
            else if (!str && c == ')') paren--;
            else if (!str && brace == 0 && paren == 0 && c == '\'' && s[i + 1] == 's' && (i + 2 >= s.Length || s[i + 2] == ' '))
                return i;
        }
        return -1;
    }

    private static (string, string?) SplitFirst(string s, string sep)
    {
        int brace = 0, paren = 0;
        bool str = false;
        for (int i = 0; i + sep.Length <= s.Length; i++)
        {
            char c = s[i];
            if (c == '"') str = !str;
            else if (!str && c == '{') brace++;
            else if (!str && c == '}') brace--;
            else if (!str && c == '(') paren++;
            else if (!str && c == ')') paren--;
            if (!str && brace == 0 && paren == 0 && string.Compare(s, i, sep, 0, sep.Length, StringComparison.OrdinalIgnoreCase) == 0)
                return (s.Substring(0, i).Trim(), s.Substring(i + sep.Length).Trim());
        }
        return (s.Trim(), null);
    }

    private static List<string> SplitCommas(string s)
    {
        var parts = new List<string>();
        int brace = 0, paren = 0;
        bool str = false;
        int start = 0;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '"') str = !str;
            else if (!str && c == '{') brace++;
            else if (!str && c == '}') brace--;
            else if (!str && c == '(') paren++;
            else if (!str && c == ')') paren--;
            else if (!str && brace == 0 && paren == 0 && c == ',')
            {
                parts.Add(s.Substring(start, i - start));
                start = i + 1;
            }
        }
        parts.Add(s.Substring(start));
        return parts;
    }

    private static (string field, string value) SplitFieldValue(string chunk)
    {
        var tokens = chunk.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var field = new List<string>();
        for (int i = 0; i < tokens.Length; i++)
        {
            if (field.Count > 0 && IsValueStart(tokens[i]))
                return (string.Join(" ", field), string.Join(" ", tokens.Skip(i)));
            field.Add(tokens[i]);
        }
        if (tokens.Length >= 2)
            return (string.Join(" ", tokens.Take(tokens.Length - 1)), tokens[^1]);
        return (chunk.Trim(), "");
    }

    private static bool IsValueStart(string token)
    {
        if (token.Length == 0) return false;
        char c = token[0];
        if (c == '{' || c == '"' || c == '(' || c == '.' || c == '-' || c == '+' || char.IsDigit(c))
            return true;
        if (token.Contains('-'))
            return true;
        switch (token.ToLower())
        {
            case "server": case "true": case "false": case "null": case "pi":
            case "me": case "player": case "victim": case "attacker": return true;
            default: return false;
        }
    }

    [StructLayout(LayoutKind.Explicit)]
    internal struct CAttackerInfo
    {
        public CAttackerInfo(CEntityInstance attacker)
        {
            NeedInit = false;
            IsWorld = true;
            Attacker = attacker.EntityHandle.Raw;
            if (attacker.DesignerName != "cs_player_controller") return;

            var controller = attacker.As<CCSPlayerController>();
            IsWorld = false;
            IsPawn = true;
            AttackerUserId = (ushort)(controller.UserId ?? 0xFFFF);
            TeamNum = controller.TeamNum;
            TeamChecked = controller.TeamNum;
        }

        [FieldOffset(0x0)] public bool NeedInit;
        [FieldOffset(0x1)] public bool IsPawn;
        [FieldOffset(0x2)] public bool IsWorld;
        [FieldOffset(0x4)] public uint Attacker;
        [FieldOffset(0x8)] public ushort AttackerUserId;
        [FieldOffset(0x0C)] public int TeamChecked;
        [FieldOffset(0x10)] public int TeamNum;
    }

    public static void TakeFakeDamage(CCSPlayerController? player, CCSPlayerController target, int damage)
    {
        if (player == null || !player.IsValid || !target.IsValid) return;

        var sizeInfo = Schema.GetClassSize("CTakeDamageInfo");
        var ptrInfo = Marshal.AllocHGlobal(sizeInfo);

        for (var i = 0; i < sizeInfo; i++)
            Marshal.WriteByte(ptrInfo, i, 0);

        var damageInfo = new CTakeDamageInfo(ptrInfo);
        var attackerInfo = new CAttackerInfo(player);

        Marshal.StructureToPtr(attackerInfo, new IntPtr(ptrInfo.ToInt64() + 0x98), false);

        Schema.SetSchemaValue(damageInfo.Handle, "CTakeDamageInfo", "m_hInflictor", player.Pawn.Raw);
        Schema.SetSchemaValue(damageInfo.Handle, "CTakeDamageInfo", "m_hAttacker", player.Pawn.Raw);

        damageInfo.Damage = damage;

        if (target.Pawn.Value == null)
        {
            Marshal.FreeHGlobal(ptrInfo);
            return;
        }

        var sizeResult = Schema.GetClassSize("CTakeDamageResult");
        var ptrResult = Marshal.AllocHGlobal(sizeResult);

        for (var i = 0; i < sizeResult; i++)
            Marshal.WriteByte(ptrResult, i, 0);

        var damageResult = new CTakeDamageResult(ptrResult);

        VirtualFunctions.CBaseEntity_TakeDamageOldFunc.Invoke(target.Pawn.Value, damageInfo, damageResult);

        Marshal.FreeHGlobal(ptrInfo);
        Marshal.FreeHGlobal(ptrResult);
    }
}
