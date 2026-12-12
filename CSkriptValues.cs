using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Cvars;
using CounterStrikeSharp.API.Modules.Entities.Constants;
using CounterStrikeSharp.API.Modules.Memory;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;
using CounterStrikeSharp.API.Modules.UserMessages;
using CounterStrikeSharp.API.Modules.Utils;
using System.Drawing;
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
    public object? eval(string expr, ScriptContext ctx) => compileExpr(expr).Eval(this, ctx);
    private string evalStr(string expr, ScriptContext ctx) => Str(eval(expr, ctx));
    private double evalNum(string expr, ScriptContext ctx) => Num(eval(expr, ctx));
    private bool evalBool(string expr, ScriptContext ctx) => Bool(eval(expr, ctx));
    private bool evalBool(ExprNode? node, string fallback, ScriptContext ctx) => Bool(node != null ? node.Eval(this, ctx) : eval(fallback, ctx));

    public string expand(string s, ScriptContext ctx)
    {
        if (s.IndexOf('%') < 0 && s.IndexOf('{') < 0)
            return s;
        return Str(compileTemplate(s).Eval(this, ctx));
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
            case uint u: return u.ToString(CultureInfo.InvariantCulture);
            case long l: return l.ToString(CultureInfo.InvariantCulture);
            case ulong ul: return ul.ToString(CultureInfo.InvariantCulture);
            case nint h: return ((long)h).ToString(CultureInfo.InvariantCulture);
            case CCSPlayerController p: return p.IsValid ? p.PlayerName : "";
            case Vector3 vec: return $"{vec.X:0.##} {vec.Y:0.##} {vec.Z:0.##}";
            case Ang ang: return $"{ang.P:0.##} {ang.Y:0.##} {ang.R:0.##}";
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
            case uint u: return u;
            case long l: return l;
            case ulong ul: return ul;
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
        if (v is List<object?> lst) return lst.Count;
        if (v is Dictionary<string, object?> dict) return dict.Count;
        if (v is RegistryCollection rc) return rc.Count;
        if (v is string s) return s.Length;
        return 0;
    }

    private static int ToInt(object? v) => (int)Math.Round(Num(v));

    private static nint ToHandle(object? v)
    {
        if (v is nint h) return h;
        if (v is RegistryEntry e) return e.Handle;
        if (v is CBaseEntity ent) return ent.Handle;
        if (v is string s && long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l)) return (nint)l;
        return (nint)(long)Math.Round(Num(v));
    }

    private static Vector3 ToVec(object? v)
    {
        if (v is Vector3 vec) return vec;
        if (v is CCSPlayerController p)
        {
            var o = p.PlayerPawn?.Value?.AbsOrigin;
            if (o != null) return new Vector3(o.X, o.Y, o.Z);
        }
        if (v is CBaseEntity e && e.AbsOrigin != null)
            return new Vector3(e.AbsOrigin.X, e.AbsOrigin.Y, e.AbsOrigin.Z);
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

    private CBaseEntity? toEntity(object? v)
    {
        if (v is CCSPlayerController c) return c.PlayerPawn?.Value;
        if (v is CBaseEntity e) return e;
        if (v is RegistryEntry r && r.Handle != nint.Zero) return new CBaseEntity(r.Handle);
        if (v is nint h && h != nint.Zero) return new CBaseEntity(h);
        return null;
    }

    private CBaseModelEntity? toModelEntity(object? v)
    {
        if (v is CCSPlayerController c) return c.PlayerPawn?.Value;
        if (v is CBaseModelEntity m) return m;
        if (v is CBaseEntity e && e.Handle != nint.Zero) return new CBaseModelEntity(e.Handle);
        if (v is RegistryEntry r && r.Handle != nint.Zero) return new CBaseModelEntity(r.Handle);
        if (v is nint h && h != nint.Zero) return new CBaseModelEntity(h);
        return null;
    }

    private CCSPlayerController? toController(object? v)
    {
        if (v is CCSPlayerController c) return c;
        if (v is CCSPlayerPawn pw && pw.Controller.Value != null) return pw.Controller.Value.As<CCSPlayerController>();
        return null;
    }

    private CCSPlayerPawn? toPawn(object? v)
    {
        if (v is CCSPlayerPawn pw) return pw;
        if (v is CCSPlayerController c) return c.PlayerPawn?.Value;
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
            return resolveOption(key.Substring(1), ctx);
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

    private object? resolveOption(string name, ScriptContext? ctx = null)
    {
        string? raw = null;
        if (ctx != null && ctx.Source.Length > 0 && fileOptions.TryGetValue(ctx.Source, out var scoped) && scoped.TryGetValue(name, out var scopedVal))
            raw = scopedVal;
        else if (options.TryGetValue(name, out var globalVal))
            raw = globalVal;

        if (raw == null)
            return null;
        raw = raw.Trim();
        if (raw.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
        if (raw.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
        if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double num)) return num;
        string unquoted = raw.Trim('"');
        if (ctx != null && (unquoted.IndexOf('%') >= 0 || unquoted.IndexOf('{') >= 0))
            return expand(unquoted, ctx);
        return unquoted;
    }

    private string cooldownKey(string name, object? target)
    {
        if (target == null) return name + "::global";
        var p = toController(target);
        if (p != null && p.IsValid) return $"{name}::{p.SteamID}";
        return $"{name}::{Str(target)}";
    }

    public double cooldownLeft(string name, object? target)
    {
        string key = cooldownKey(name, target);
        if (!cooldowns.TryGetValue(key, out double expires))
            return 0;
        double left = expires - Server.CurrentTime;
        if (left <= 0)
        {
            cooldowns.Remove(key);
            return 0;
        }
        return left;
    }

    private void setCooldown(string name, object? target, double seconds)
    {
        cooldowns[cooldownKey(name, target)] = Server.CurrentTime + Math.Max(0, seconds);
    }

    private void deleteCooldown(string name, object? target)
    {
        cooldowns.Remove(cooldownKey(name, target));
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

    public TraceResult? rayTrace(Vector3 a, Vector3 b, CBaseEntity? ignore = null)
    {
        var options = new TraceOptions { InteractsWith = Contents.Solid };
        return Trace.TraceEndShape(new VectorCS(a.X, a.Y, a.Z), new VectorCS(b.X, b.Y, b.Z), ignore, options);
    }

    public Vector3 eyePosOf(object? target)
    {
        var pw = toPawn(target);
        if (pw == null || !pw.IsValid || pw.AbsOrigin == null) return Vector3.Zero;
        float vz = pw.ViewOffset != null && pw.ViewOffset.Z > 10f
            ? pw.ViewOffset.Z
            : (((PlayerFlags)pw.Flags & PlayerFlags.FL_DUCKING) != 0 ? 46f : 64f);
        return new Vector3(pw.AbsOrigin.X, pw.AbsOrigin.Y, pw.AbsOrigin.Z + vz);
    }

    public Ang? anglesOf(object? target)
    {
        if (target is Ang a) return a;
        var pw = toPawn(target);
        if (pw != null && pw.IsValid && pw.EyeAngles != null)
            return new Ang(pw.EyeAngles.X, pw.EyeAngles.Y, pw.EyeAngles.Z);
        var ent = toEntity(target);
        if (ent != null && ent.IsValid && ent.AbsRotation != null)
            return new Ang(ent.AbsRotation.X, ent.AbsRotation.Y, ent.AbsRotation.Z);
        return null;
    }

    public Vector3 forwardVectorOf(object? target)
    {
        var ang = anglesOf(target);
        if (!ang.HasValue) return Vector3.UnitX;
        double pitch = ang.Value.P * (Math.PI / 180.0);
        double yaw = ang.Value.Y * (Math.PI / 180.0);
        return Vector3.Normalize(new Vector3(
            (float)(Math.Cos(pitch) * Math.Cos(yaw)),
            (float)(Math.Cos(pitch) * Math.Sin(yaw)),
            (float)(-Math.Sin(pitch))
        ));
    }

    public Vector3 rightVectorOf(object? target)
    {
        var fwd = forwardVectorOf(target);
        var right = Vector3.Cross(fwd, Vector3.UnitZ);
        return right.LengthSquared() > 1e-6f ? Vector3.Normalize(right) : Vector3.UnitY;
    }

    public Vector3 upVectorOf(object? target)
    {
        var fwd = forwardVectorOf(target);
        var right = rightVectorOf(target);
        return Vector3.Normalize(Vector3.Cross(right, fwd));
    }

    public TraceResult? aimTraceOf(object? target, float dist = 8192f)
    {
        var eye = eyePosOf(target);
        var fwd = forwardVectorOf(target);
        return rayTrace(eye, eye + fwd * dist);
    }

#pragma warning disable CS0618
    public object? getConVarVal(string name)
    {
        var cv = ConVar.Find(name);
        if (cv == null) return null;
        return cv.Type switch
        {
            ConVarType.Bool => cv.GetPrimitiveValue<bool>(),
            ConVarType.Int16 => (double)cv.GetPrimitiveValue<short>(),
            ConVarType.UInt16 => (double)cv.GetPrimitiveValue<ushort>(),
            ConVarType.Int32 => (double)cv.GetPrimitiveValue<int>(),
            ConVarType.UInt32 => (double)cv.GetPrimitiveValue<uint>(),
            ConVarType.Int64 => (double)cv.GetPrimitiveValue<long>(),
            ConVarType.UInt64 => (double)cv.GetPrimitiveValue<ulong>(),
            ConVarType.Float32 => (double)cv.GetPrimitiveValue<float>(),
            ConVarType.Float64 => cv.GetPrimitiveValue<double>(),
            _ => cv.StringValue
        };
    }

    public void setConVarVal(string name, object? value)
    {
        var cv = ConVar.Find(name);
        if (cv == null)
        {
            Server.ExecuteCommand($"{name} \"{Str(value)}\"");
            return;
        }
        switch (cv.Type)
        {
            case ConVarType.Bool: cv.SetValue(Bool(value)); break;
            case ConVarType.Int16: cv.SetValue((short)ToInt(value)); break;
            case ConVarType.UInt16: cv.SetValue((ushort)Math.Max(0, ToInt(value))); break;
            case ConVarType.Int32: cv.SetValue(ToInt(value)); break;
            case ConVarType.UInt32: cv.SetValue((uint)Math.Max(0, ToInt(value))); break;
            case ConVarType.Int64: cv.SetValue((long)Math.Round(Num(value))); break;
            case ConVarType.UInt64: cv.SetValue((ulong)Math.Max(0, Math.Round(Num(value)))); break;
            case ConVarType.Float32: cv.SetValue((float)Num(value)); break;
            case ConVarType.Float64: cv.SetValue(Num(value)); break;
            default: cv.SetValue(Str(value)); break;
        }
    }
#pragma warning restore CS0618

    public CCSPlayerController? findPlayerByName(string query)
    {
        foreach (var p in Utilities.GetPlayers())
            if (p.IsValid && p.PlayerName.Contains(query, StringComparison.OrdinalIgnoreCase))
                return p;
        return null;
    }

    public CCSPlayerController? findPlayerBySteamId(string sid)
    {
        foreach (var p in Utilities.GetPlayers())
            if (p.IsValid && p.SteamID.ToString() == sid)
                return p;
        return null;
    }

    public CCSPlayerController? randomPlayer(int teamFilter, bool aliveOnly)
    {
        var list = Utilities.GetPlayers().Where(p =>
            p.IsValid &&
            p.Connected == PlayerConnectedState.Connected &&
            (teamFilter == -1 || p.TeamNum == teamFilter) &&
            (!aliveOnly || p.PawnIsAlive)
        ).ToList();
        if (list.Count == 0) return null;
        return list[rng.Next(list.Count)];
    }

    public CCSPlayerController? nearestPlayerTo(object? target)
    {
        var self = toController(target);
        Vector3 origin = ToVec(target);
        CCSPlayerController? best = null;
        float bestDist = float.MaxValue;

        foreach (var p in Utilities.GetPlayers())
        {
            if (!p.IsValid || !p.PawnIsAlive) continue;
            if (self != null && p.Slot == self.Slot) continue;
            var pos = p.PlayerPawn?.Value?.AbsOrigin;
            if (pos == null) continue;
            float d = Vector3.Distance(origin, new Vector3(pos.X, pos.Y, pos.Z));
            if (d < bestDist)
            {
                bestDist = d;
                best = p;
            }
        }
        return best;
    }

    public int teamScore(int teamNum)
    {
        foreach (var team in Utilities.FindAllEntitiesByDesignerName<CCSTeam>("cs_team_manager"))
            if (team.IsValid && team.TeamNum == teamNum)
                return team.Score;
        return 0;
    }

    public void setTeamScore(int teamNum, int score)
    {
        foreach (var team in Utilities.FindAllEntitiesByDesignerName<CCSTeam>("cs_team_manager"))
            if (team.IsValid && team.TeamNum == teamNum)
            {
                team.Score = score;
                notifyChange(team, "CTeam", "m_iScore");
            }
    }

    public double bombTimeLeft()
    {
        var c4 = Utilities.FindAllEntitiesByDesignerName<CPlantedC4>("planted_c4").FirstOrDefault();
        if (c4 == null || !c4.IsValid || c4.BombDefused || c4.HasExploded) return 0;
        return Math.Max(0, c4.C4Blow - Server.CurrentTime);
    }

    public Vector3? bombPosition()
    {
        var c4 = Utilities.FindAllEntitiesByDesignerName<CPlantedC4>("planted_c4").FirstOrDefault();
        if (c4 == null || !c4.IsValid || c4.AbsOrigin == null) return null;
        return new Vector3(c4.AbsOrigin.X, c4.AbsOrigin.Y, c4.AbsOrigin.Z);
    }

    public Ang angleFromTo(Vector3 a, Vector3 b)
    {
        Vector3 d = b - a;
        float horiz = MathF.Sqrt(d.X * d.X + d.Y * d.Y);
        float pitch = (float)(-Math.Atan2(d.Z, horiz) * (180.0 / Math.PI));
        float yaw = (float)(Math.Atan2(d.Y, d.X) * (180.0 / Math.PI));
        return new Ang(pitch, yaw, 0f);
    }

    public Vector3 randomUnitVec()
    {
        double z = rng.NextDouble() * 2.0 - 1.0;
        double theta = rng.NextDouble() * Math.PI * 2.0;
        double r = Math.Sqrt(Math.Max(0.0, 1.0 - z * z));
        return new Vector3((float)(r * Math.Cos(theta)), (float)(r * Math.Sin(theta)), (float)z);
    }

    public double unixTime() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public object? getSchemaField(object? target, string kind, string cls, string field)
    {
        var ent = toEntity(target);
        if (ent == null || !ent.IsValid) return null;
        return kind.ToLower() switch
        {
            "int" => (double)Schema.GetSchemaValue<int>(ent.Handle, cls, field),
            "float" => (double)Schema.GetSchemaValue<float>(ent.Handle, cls, field),
            "bool" => Schema.GetSchemaValue<bool>(ent.Handle, cls, field),
            "string" => Schema.GetSchemaValue<string>(ent.Handle, cls, field),
            _ => null
        };
    }

    public void setSchemaField(object? target, string kind, string cls, string field, object? val)
    {
        var ent = toEntity(target);
        if (ent == null || !ent.IsValid) return;
        switch (kind.ToLower())
        {
            case "int": Schema.SetSchemaValue(ent.Handle, cls, field, ToInt(val)); break;
            case "float": Schema.SetSchemaValue(ent.Handle, cls, field, (float)Num(val)); break;
            case "bool": Schema.SetSchemaValue(ent.Handle, cls, field, Bool(val)); break;
            case "string": Schema.SetSchemaValue(ent.Handle, cls, field, Str(val)); break;
        }
        notifyChange(ent, cls, field);
    }

    public int entityCount(string? designerName = null)
    {
        if (string.IsNullOrEmpty(designerName))
            return Utilities.GetAllEntities().Count(e => e.IsValid);
        return Utilities.FindAllEntitiesByDesignerName<CBaseEntity>(designerName).Count(e => e.IsValid);
    }

    public object? listElement(object? v, int mode)
    {
        if (v is ListView lv)
        {
            var entries = lv.Entries();
            if (entries.Count == 0) return null;
            if (mode == 0) return entries[0].value;
            if (mode == 1) return entries[^1].value;
            return entries[rng.Next(entries.Count)].value;
        }
        return null;
    }

    public double randomDouble(double min, double max) => min + rng.NextDouble() * (max - min);
    public double randomInt(double min, double max) => rng.Next((int)Math.Round(min), (int)Math.Round(max) + 1);
    public int playerCount() => Utilities.GetPlayers().Count(p => p.IsValid);
    public int aliveCount() => Utilities.GetPlayers().Count(p => p.IsValid && p.PawnIsAlive);
    public int teamPlayerCount(int team) => Utilities.GetPlayers().Count(p => p.IsValid && p.TeamNum == team);
    public string mapName() => Server.MapName;
    public int maxPlayers() => Server.MaxPlayers;
    public int tickCount() => Server.TickCount;
    public double engineTime() => Server.EngineTime;
    public double frameTime() => Server.FrameTime;

    public object? getPropertyChain(object? target, IReadOnlyList<string> words)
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

    private static object? ResolveRegistryField(RegistryEntry entry, IReadOnlyList<string> words, int idx, out int taken)
    {
        for (int len = Math.Min(3, words.Count - idx); len >= 1; len--)
        {
            string key = len == 1
                ? words[idx]
                : len == 2
                    ? words[idx] + " " + words[idx + 1]
                    : words[idx] + " " + words[idx + 1] + " " + words[idx + 2];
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
            case "eye angles": case "eye position": case "view offset": case "active weapon":
            case "designer name": case "move type": case "max health": case "hit point":
            case "end pos": case "has helmet": case "has defuser": case "in buyzone":
            case "on ground": case "in air": case "in water": case "flash alpha":
            case "flash duration": case "damage dealt": case "voice flags": case "weapon count":
            case "reserve ammo": case "max clip": case "max reserve": case "weapon damage":
            case "weapon range": case "weapon speed": case "cycle time": case "armor ratio":
            case "headshot multiplier": case "is full auto": case "weapon price": case "kill award":
            case "next attack": case "next primary attack": case "next secondary attack":
            case "no block": case "aim position": case "aim entity":
            case "aim target": case "length squared": case "water level": case "render color":
                return true;
            default: return false;
        }
    }

    private object? getPropertyOne(object? target, string name)
    {
        if (target is Dictionary<string, object?> map)
        {
            if (name == "count" || name == "size" || name == "length") return (double)map.Count;
            if (name == "keys") return map.Keys.Cast<object?>().ToList();
            if (name == "values") return map.Values.ToList();
            return map.TryGetValue(name, out var mv) ? mv : null;
        }
        if (target is List<object?> list)
        {
            if (name == "count" || name == "size" || name == "length") return (double)list.Count;
            if (name == "first") return list.Count > 0 ? list[0] : null;
            if (name == "last") return list.Count > 0 ? list[^1] : null;
            return null;
        }
        if (target is CCSPlayerController p)
        {
            var pawn = p.PlayerPawn?.Value;
            switch (name)
            {
                case "slot": return (double)p.Slot;
                case "name": return p.PlayerName;
                case "userid": return p.UserId.HasValue ? (double)p.UserId.Value : null;
                case "steamid": return p.SteamID.ToString();
                case "steamid2": return p.AuthorizedSteamID?.SteamId2 ?? "";
                case "steamid3": return p.AuthorizedSteamID?.SteamId3 ?? "";
                case "ip": return p.IpAddress ?? "";
                case "team": return (double)p.TeamNum;
                case "clan": return p.Clan;
                case "ping": return (double)p.Ping;
                case "score": return (double)p.Score;
                case "mvps": return (double)p.MVPs;
                case "fov": return (double)p.DesiredFOV;
                case "kills": return p.ActionTrackingServices?.MatchStats != null ? (double)p.ActionTrackingServices.MatchStats.Kills : 0.0;
                case "deaths": return p.ActionTrackingServices?.MatchStats != null ? (double)p.ActionTrackingServices.MatchStats.Deaths : 0.0;
                case "assists": return p.ActionTrackingServices?.MatchStats != null ? (double)p.ActionTrackingServices.MatchStats.Assists : 0.0;
                case "damage dealt": return p.ActionTrackingServices?.MatchStats != null ? (double)p.ActionTrackingServices.MatchStats.Damage : 0.0;
                case "money": return p.InGameMoneyServices != null ? (double)p.InGameMoneyServices.Account : null;
                case "voice flags": return (double)(uint)p.VoiceFlags;
                case "muted": return (p.VoiceFlags & VoiceFlags.Muted) != 0;
                case "gagged": return gaggedPlayers.Contains(p.SteamID);
                case "glowing": return playerIsGlowing(p);
                case "hidden": return playerIsHidden(p);
                case "buttons": return (double)(ulong)p.Buttons;
                case "alive": return p.PawnIsAlive;
                case "pawn": return pawn;
                case "controller": return p;
                case "active weapon": return pawn?.WeaponServices?.ActiveWeapon.Value;
                case "weapon count": return pawn?.WeaponServices?.MyWeapons != null ? (double)pawn.WeaponServices.MyWeapons.Count : 0.0;
                case "health": return pawn != null ? (double)pawn.Health : null;
                case "max health": return pawn != null ? (double)pawn.MaxHealth : null;
                case "armor": return pawn != null ? (double)pawn.ArmorValue : null;
                case "has helmet": return pawn?.ItemServices != null && new CCSPlayer_ItemServices(pawn.ItemServices.Handle).HasHelmet;
                case "has defuser": return pawn?.ItemServices != null && new CCSPlayer_ItemServices(pawn.ItemServices.Handle).HasDefuser;
                case "gravity": return pawn != null ? (double)pawn.GravityScale : null;
                case "speed": return pawn != null ? (double)pawn.VelocityModifier : null;
                case "move type": return pawn != null ? pawn.MoveType : null;
                case "scoped": return pawn != null && pawn.IsScoped;
                case "in buyzone": return pawn != null && pawn.InBuyZone;
                case "on ground": return pawn != null && ((PlayerFlags)pawn.Flags & PlayerFlags.FL_ONGROUND) != 0;
                case "in air": return pawn != null && ((PlayerFlags)pawn.Flags & PlayerFlags.FL_ONGROUND) == 0;
                case "ducking": return pawn != null && ((PlayerFlags)pawn.Flags & PlayerFlags.FL_DUCKING) != 0;
                case "frozen": return pawn != null && (pawn.MoveType == MoveType_t.MOVETYPE_NONE || ((PlayerFlags)pawn.Flags & PlayerFlags.FL_FROZEN) != 0);
                case "flash duration": return pawn != null ? (double)pawn.FlashDuration : 0.0;
                case "flash alpha": return pawn != null ? (double)pawn.FlashMaxAlpha : 0.0;
                case "origin": return pawn?.AbsOrigin != null ? new Vector3(pawn.AbsOrigin.X, pawn.AbsOrigin.Y, pawn.AbsOrigin.Z) : (object?)null;
                case "velocity": return pawn?.AbsVelocity != null ? new Vector3(pawn.AbsVelocity.X, pawn.AbsVelocity.Y, pawn.AbsVelocity.Z) : (object?)null;
                case "view offset": return pawn?.ViewOffset != null ? new Vector3(pawn.ViewOffset.X, pawn.ViewOffset.Y, pawn.ViewOffset.Z) : (object?)null;
                case "eye position": return eyePosOf(p);
                case "eye angles": return pawn?.EyeAngles != null ? new Ang(pawn.EyeAngles.X, pawn.EyeAngles.Y, pawn.EyeAngles.Z) : (object?)null;
                case "rotation": return pawn?.AbsRotation != null ? new Ang(pawn.AbsRotation.X, pawn.AbsRotation.Y, pawn.AbsRotation.Z) : (object?)null;
                case "model": return pawn?.CBodyComponent?.SceneNode?.GetSkeletonInstance()?.ModelState?.ModelName ?? "";
                case "scale": return pawn?.CBodyComponent?.SceneNode != null ? (double)pawn.CBodyComponent.SceneNode.Scale : 1.0;
                case "aim position": return aimTraceOf(p) is TraceResult trp ? new Vector3(trp.EndPos.X, trp.EndPos.Y, trp.EndPos.Z) : (object?)null;
                case "aim entity": case "aim target":
                    var tre = aimTraceOf(p)?.HitEntity();
                    if (tre == null) return null;
                    var hitEnt = new CBaseEntity(tre.Handle);
                    if (hitEnt.IsValid && hitEnt.IsPlayerPawn())
                        return hitEnt.As<CCSPlayerPawn>().Controller.Value?.As<CCSPlayerController>();
                    return hitEnt;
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
                case "eye position": return eyePosOf(pw);
                case "eye angles": return pw.EyeAngles != null ? new Ang(pw.EyeAngles.X, pw.EyeAngles.Y, pw.EyeAngles.Z) : (object?)null;
                case "rotation": return pw.AbsRotation != null ? new Ang(pw.AbsRotation.X, pw.AbsRotation.Y, pw.AbsRotation.Z) : (object?)null;
                case "controller": return pw.Controller.Value != null ? pw.Controller.Value.As<CCSPlayerController>() : null;
                case "active weapon": return pw.WeaponServices?.ActiveWeapon.Value;
                case "health": return (double)pw.Health;
                case "max health": return (double)pw.MaxHealth;
                case "armor": return (double)pw.ArmorValue;
                case "gravity": return (double)pw.GravityScale;
                case "speed": return (double)pw.VelocityModifier;
                case "move type": return pw.MoveType;
                case "scoped": return pw.IsScoped;
                case "in buyzone": return pw.InBuyZone;
                case "on ground": return ((PlayerFlags)pw.Flags & PlayerFlags.FL_ONGROUND) != 0;
                case "in air": return ((PlayerFlags)pw.Flags & PlayerFlags.FL_ONGROUND) == 0;
                case "ducking": return ((PlayerFlags)pw.Flags & PlayerFlags.FL_DUCKING) != 0;
                case "flags": return (double)pw.Flags;
                case "flash duration": return (double)pw.FlashDuration;
                case "flash alpha": return (double)pw.FlashMaxAlpha;
                case "has helmet": return pw.ItemServices != null && new CCSPlayer_ItemServices(pw.ItemServices.Handle).HasHelmet;
                case "has defuser": return pw.ItemServices != null && new CCSPlayer_ItemServices(pw.ItemServices.Handle).HasDefuser;
                case "model": return pw.CBodyComponent?.SceneNode?.GetSkeletonInstance()?.ModelState?.ModelName ?? "";
                case "scale": return pw.CBodyComponent?.SceneNode != null ? (double)pw.CBodyComponent.SceneNode.Scale : 1.0;
                case "handle": return pw.Handle;
                case "index": return (double)pw.Index;
                default: return null;
            }
        }

        if (target is CBasePlayerWeapon w)
        {
            var vd = w.VData?.As<CCSWeaponBaseVData>();
            switch (name)
            {
                case "designer name": return w.DesignerName;
                case "handle": return w.Handle;
                case "index": return (double)w.Index;
                case "origin": return w.AbsOrigin != null ? new Vector3(w.AbsOrigin.X, w.AbsOrigin.Y, w.AbsOrigin.Z) : (object?)null;
                case "velocity": return w.AbsVelocity != null ? new Vector3(w.AbsVelocity.X, w.AbsVelocity.Y, w.AbsVelocity.Z) : (object?)null;
                case "rotation": return w.AbsRotation != null ? new Ang(w.AbsRotation.X, w.AbsRotation.Y, w.AbsRotation.Z) : (object?)null;
                case "move type": return w.MoveType;
                case "clip": case "clip1": return (double)w.Clip1;
                case "clip2": return (double)w.Clip2;
                case "reserve": case "reserve ammo": return (double)w.ReserveAmmo[0];
                case "next attack": case "next primary attack": return (double)w.NextPrimaryAttackTick;
                case "next secondary attack": return (double)w.NextSecondaryAttackTick;
                case "max clip": return vd != null ? (double)vd.MaxClip1 : null;
                case "max reserve": return vd != null ? (double)vd.PrimaryReserveAmmoMax : null;
                case "weapon damage": return vd != null ? (double)vd.Damage : null;
                case "weapon range": return vd != null ? (double)vd.Range : null;
                case "weapon speed": return vd != null ? (double)vd.MaxSpeed.Values[0] : null;
                case "cycle time": return vd != null ? (double)vd.CycleTime.Values[0] : null;
                case "armor ratio": return vd != null ? (double)vd.ArmorRatio : null;
                case "penetration": return vd != null ? (double)vd.Penetration : null;
                case "headshot multiplier": return vd != null ? (double)vd.HeadshotMultiplier : null;
                case "spread": return vd != null ? (double)vd.Spread.Values[0] : null;
                case "bullets": return vd != null ? (double)vd.NumBullets : null;
                case "is full auto": return vd != null && vd.IsFullAuto;
                case "weapon price": return vd != null ? (double)vd.Price : null;
                case "kill award": return vd != null ? (double)vd.KillAward : null;
                case "owner":
                    var own = w.OwnerEntity.Value;
                    if (own != null && own.IsValid && own.IsPlayerPawn())
                        return own.As<CCSPlayerPawn>().Controller.Value?.As<CCSPlayerController>();
                    return own;
                default: return null;
            }
        }

        if (target is CBaseEntity be)
        {
            switch (name)
            {
                case "designer name": case "classname": return be.DesignerName;
                case "handle": return be.Handle;
                case "index": return (double)be.Index;
                case "health": return (double)be.Health;
                case "max health": return (double)be.MaxHealth;
                case "team": return (double)be.TeamNum;
                case "gravity": return (double)be.GravityScale;
                case "move type": return be.MoveType;
                case "flags": return (double)be.Flags;
                case "origin": return be.AbsOrigin != null ? new Vector3(be.AbsOrigin.X, be.AbsOrigin.Y, be.AbsOrigin.Z) : (object?)null;
                case "velocity": return be.AbsVelocity != null ? new Vector3(be.AbsVelocity.X, be.AbsVelocity.Y, be.AbsVelocity.Z) : (object?)null;
                case "rotation": return be.AbsRotation != null ? new Ang(be.AbsRotation.X, be.AbsRotation.Y, be.AbsRotation.Z) : (object?)null;
                case "scale": return be.CBodyComponent?.SceneNode != null ? (double)be.CBodyComponent.SceneNode.Scale : 1.0;
                case "owner": return be.OwnerEntity.Value;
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
                case "length squared": return (double)v.LengthSquared();
                case "normalized": return v.LengthSquared() > 1e-8f ? Vector3.Normalize(v) : Vector3.Zero;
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
        Server.NextFrame(() =>
        {
            if (entity.IsValid)
                Utilities.SetStateChanged(entity, className, fieldName, 0);
        });
    }

    private void setEntityColor(object? target, int r, int g, int b, int a = 255)
    {
        var model = toModelEntity(target);
        if (model == null || !model.IsValid) return;
        model.RenderMode = RenderMode_t.kRenderTransAlpha;
        model.Render = Color.FromArgb(Math.Clamp(a, 0, 255), Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));
        notifyChange(model, "CBaseModelEntity", "m_clrRender");
        notifyChange(model, "CBaseModelEntity", "m_nRenderMode");
    }

    private void setEntityInvisible(object? target, bool invisible)
    {
        var model = toModelEntity(target);
        if (model == null || !model.IsValid) return;
        model.RenderMode = invisible ? RenderMode_t.kRenderNone : RenderMode_t.kRenderNormal;
        model.Render = Color.FromArgb(invisible ? 0 : 255, 255, 255, 255);
        notifyChange(model, "CBaseModelEntity", "m_nRenderMode");
        notifyChange(model, "CBaseModelEntity", "m_clrRender");
    }

    private void setEntityScale(object? target, float scale)
    {
        var ent = toEntity(target);
        if (ent == null || !ent.IsValid) return;
        var node = ent.CBodyComponent?.SceneNode;
        if (node == null) return;
        node.GetSkeletonInstance().Scale = scale;
        ent.AcceptInput("SetScale", null, null, scale.ToString(CultureInfo.InvariantCulture));
        notifyChange(ent, "CBaseEntity", "m_CBodyComponent");
    }

    private void setPlayerFrozen(CCSPlayerController p, bool frozen)
    {
        var pawn = p.PlayerPawn?.Value;
        if (pawn == null || !pawn.IsValid) return;
        pawn.MoveType = frozen ? MoveType_t.MOVETYPE_NONE : MoveType_t.MOVETYPE_WALK;
        pawn.ActualMoveType = frozen ? MoveType_t.MOVETYPE_NONE : MoveType_t.MOVETYPE_WALK;
        notifyChange(pawn, "CBaseEntity", "m_MoveType");
    }

    private void setPlayerNoclip(CCSPlayerController p, bool enabled)
    {
        var pawn = p.PlayerPawn?.Value;
        if (pawn == null || !pawn.IsValid) return;
        pawn.MoveType = enabled ? MoveType_t.MOVETYPE_NOCLIP : MoveType_t.MOVETYPE_WALK;
        pawn.ActualMoveType = enabled ? MoveType_t.MOVETYPE_NOCLIP : MoveType_t.MOVETYPE_WALK;
        notifyChange(pawn, "CBaseEntity", "m_MoveType");
    }

    private void sendFade(CCSPlayerController player, int r, int g, int b, int a, double durationSec)
    {
        if (!player.IsValid) return;
        var um = UserMessage.FromPartialName("Fade");
        if (um == null) return;
        int dur = (int)Math.Clamp(durationSec * 512.0, 1, 65535);
        um.SetInt("duration", dur);
        um.SetInt("hold_time", dur);
        um.SetInt("flags", 0x0001);
        um.SetInt("clr", (r & 0xFF) | ((g & 0xFF) << 8) | ((b & 0xFF) << 16) | ((a & 0xFF) << 24));
        um.Send(player);
    }

    private void setProperty(object? target, string prop, object? value, ScriptContext ctx)
    {
        if (target is Dictionary<string, object?> map)
        {
            map[prop] = value;
            return;
        }
        if (prop == "move type")
        {
            MoveType_t mt = value is MoveType_t m ? m : MoveType_t.MOVETYPE_FLY;
            var ent = toEntity(target);
            if (ent != null && ent.IsValid)
            {
                ent.MoveType = mt;
                ent.ActualMoveType = mt;
                notifyChange(ent, "CBaseEntity", "m_MoveType");
            }
            return;
        }

        if (prop == "clip" || prop == "clip1")
        {
            var weapon = toWeapon(target);
            if (weapon != null && weapon.IsValid)
            {
                weapon.Clip1 = ToInt(value);
                notifyChange(weapon, "CBasePlayerWeapon", "m_iClip1");
            }
            return;
        }

        if (prop == "reserve" || prop == "reserve ammo")
        {
            var weapon = toWeapon(target);
            if (weapon != null && weapon.IsValid)
            {
                weapon.ReserveAmmo[0] = ToInt(value);
                notifyChange(weapon, "CBasePlayerWeapon", "m_pReserveAmmo");
            }
            return;
        }

        if (prop == "next attack" || prop == "next primary attack")
        {
            var weapon = toWeapon(target);
            if (weapon != null && weapon.IsValid)
            {
                weapon.NextPrimaryAttackTick = ToInt(value);
                notifyChange(weapon, "CBasePlayerWeapon", "m_nNextPrimaryAttackTick");
            }
            return;
        }

        if (prop == "next secondary attack")
        {
            var weapon = toWeapon(target);
            if (weapon != null && weapon.IsValid)
            {
                weapon.NextSecondaryAttackTick = ToInt(value);
                notifyChange(weapon, "CBasePlayerWeapon", "m_nNextSecondaryAttackTick");
            }
            return;
        }

        if (prop is "max clip" or "max reserve" or "weapon damage" or "weapon range" or "weapon speed"
            or "cycle time" or "armor ratio" or "penetration" or "headshot multiplier" or "spread"
            or "bullets" or "is full auto" or "weapon price" or "kill award")
        {
            var vd = toWeapon(target)?.VData?.As<CCSWeaponBaseVData>();
            if (vd == null) return;
            switch (prop)
            {
                case "max clip": vd.MaxClip1 = ToInt(value); break;
                case "max reserve": vd.PrimaryReserveAmmoMax = ToInt(value); break;
                case "weapon damage": vd.Damage = ToInt(value); break;
                case "weapon range": vd.Range = (float)Num(value); break;
                case "weapon speed": vd.MaxSpeed.Values[0] = (float)Num(value); break;
                case "cycle time": vd.CycleTime.Values[0] = (float)Num(value); break;
                case "armor ratio": vd.ArmorRatio = (float)Num(value); break;
                case "penetration": vd.Penetration = (float)Num(value); break;
                case "headshot multiplier": vd.HeadshotMultiplier = (float)Num(value); break;
                case "spread":
                    float sv = (float)Num(value);
                    vd.Spread.Values[0] = sv;
                    vd.Spread.Values[1] = sv;
                    break;
                case "bullets": vd.NumBullets = ToInt(value); break;
                case "is full auto": vd.IsFullAuto = Bool(value); break;
                case "weapon price": vd.Price = ToInt(value); break;
                case "kill award": vd.KillAward = ToInt(value); break;
            }
            return;
        }

        if (prop == "no block" || prop == "noblock" || prop == "solid")
        {
            var ent = toEntity(target);
            if (ent != null && ent.IsValid && ent.Collision != null)
            {
                bool passThrough = prop == "solid" ? !Bool(value) : Bool(value);
                ent.Collision.CollisionGroup = passThrough ? (byte)CollisionGroup.COLLISION_GROUP_DEBRIS : (byte)CollisionGroup.COLLISION_GROUP_PLAYER;
                notifyChange(ent, "CBaseEntity", "m_Collision");
            }
            return;
        }

        if (prop == "model")
        {
            var m = toModelEntity(target);
            if (m != null && m.IsValid) m.SetModel(Str(value));
            return;
        }

        if (prop == "scale")
        {
            setEntityScale(target, (float)Num(value));
            return;
        }

        if (prop == "alpha" || prop == "opacity")
        {
            var m = toModelEntity(target);
            if (m != null && m.IsValid)
                setEntityColor(m, m.Render.R, m.Render.G, m.Render.B, ToInt(value));
            return;
        }

        if (prop == "invisible")
        {
            setEntityInvisible(target, Bool(value));
            return;
        }

        if (prop == "origin")
        {
            var ent = toEntity(target);
            if (ent != null && ent.IsValid && value is Vector3 pos)
                ent.Teleport(new VectorCS(pos.X, pos.Y, pos.Z), null, null);
            return;
        }

        if (prop == "angles" || prop == "rotation" || prop == "eye angles")
        {
            var ent = toEntity(target);
            if (ent != null && ent.IsValid && value is Ang ang)
                ent.Teleport(null, new QAngle(ang.P, ang.Y, ang.R), null);
            return;
        }

        var controller = target as CCSPlayerController;
        var pawn = controller?.PlayerPawn?.Value ?? target as CCSPlayerPawn;

        switch (prop)
        {
            case "health":
                if (pawn != null)
                {
                    pawn.Health = (int)Math.Round(Num(value));
                    notifyChange(pawn, "CBaseEntity", "m_iHealth");
                }
                else if (target is CBaseEntity healthEnt)
                {
                    healthEnt.Health = ToInt(value);
                    notifyChange(healthEnt, "CBaseEntity", "m_iHealth");
                }
                return;
            case "max health":
            case "maxhealth":
                if (pawn != null)
                {
                    pawn.MaxHealth = (int)Math.Round(Num(value));
                    notifyChange(pawn, "CBaseEntity", "m_iMaxHealth");
                }
                return;
            case "armor":
                if (pawn != null)
                {
                    pawn.ArmorValue = (int)Math.Round(Num(value));
                    notifyChange(pawn, "CCSPlayerPawn", "m_ArmorValue");
                }
                return;
            case "helmet":
            case "has helmet":
                if (pawn?.ItemServices != null)
                {
                    new CCSPlayer_ItemServices(pawn.ItemServices.Handle).HasHelmet = Bool(value);
                    notifyChange(pawn, "CCSPlayerPawn", "m_pItemServices");
                }
                return;
            case "defuser":
            case "has defuser":
                if (pawn?.ItemServices != null)
                {
                    new CCSPlayer_ItemServices(pawn.ItemServices.Handle).HasDefuser = Bool(value);
                    notifyChange(pawn, "CCSPlayerPawn", "m_pItemServices");
                }
                return;
            case "gravity":
                if (pawn != null)
                {
                    pawn.GravityScale = (float)Num(value);
                    notifyChange(pawn, "CBaseEntity", "m_flGravityScale");
                }
                else if (target is CBaseEntity gravEnt)
                {
                    gravEnt.GravityScale = (float)Num(value);
                    notifyChange(gravEnt, "CBaseEntity", "m_flGravityScale");
                }
                return;
            case "speed":
                if (pawn != null)
                {
                    pawn.VelocityModifier = (float)Num(value);
                    notifyChange(pawn, "CCSPlayerPawn", "m_flVelocityModifier");
                }
                return;
            case "velocity":
                var velEnt = toEntity(target);
                if (velEnt != null && velEnt.IsValid && value is Vector3 vel)
                    velEnt.Teleport(null, null, new VectorCS(vel.X, vel.Y, vel.Z));
                return;
            case "money":
                if (controller?.InGameMoneyServices != null)
                {
                    controller.InGameMoneyServices.Account = (int)Math.Round(Num(value));
                    notifyChange(controller, "CCSPlayerController", "m_pInGameMoneyServices");
                }
                return;
            case "team":
                if (controller != null)
                    controller.SwitchTeam((CsTeam)(int)Math.Round(Num(value)));
                return;
            case "fov":
                if (controller != null)
                {
                    controller.DesiredFOV = (uint)Math.Clamp(ToInt(value), 20, 160);
                    notifyChange(controller, "CBasePlayerController", "m_iDesiredFOV");
                }
                return;
            case "clan":
                if (controller != null)
                {
                    controller.Clan = Str(value);
                    notifyChange(controller, "CCSPlayerController", "m_szClan");
                }
                return;
            case "name":
                if (controller != null)
                {
                    controller.PlayerName = Str(value);
                    notifyChange(controller, "CBasePlayerController", "m_iszPlayerName");
                }
                return;
            case "score":
                if (controller != null)
                {
                    controller.Score = ToInt(value);
                    notifyChange(controller, "CCSPlayerController", "m_iScore");
                }
                return;
            case "mvps":
                if (controller != null)
                {
                    controller.MVPs = ToInt(value);
                    notifyChange(controller, "CCSPlayerController", "m_iMVPs");
                }
                return;
            case "kills":
                if (controller?.ActionTrackingServices?.MatchStats != null)
                {
                    controller.ActionTrackingServices.MatchStats.Kills = ToInt(value);
                    notifyChange(controller, "CCSPlayerController", "m_pActionTrackingServices");
                }
                return;
            case "deaths":
                if (controller?.ActionTrackingServices?.MatchStats != null)
                {
                    controller.ActionTrackingServices.MatchStats.Deaths = ToInt(value);
                    notifyChange(controller, "CCSPlayerController", "m_pActionTrackingServices");
                }
                return;
            case "assists":
                if (controller?.ActionTrackingServices?.MatchStats != null)
                {
                    controller.ActionTrackingServices.MatchStats.Assists = ToInt(value);
                    notifyChange(controller, "CCSPlayerController", "m_pActionTrackingServices");
                }
                return;
            case "flash duration":
                if (pawn != null)
                {
                    pawn.FlashDuration = (float)Num(value);
                    notifyChange(pawn, "CCSPlayerPawnBase", "m_flFlashDuration");
                }
                return;
            case "flash alpha":
                if (pawn != null)
                {
                    pawn.FlashMaxAlpha = (float)Num(value);
                    notifyChange(pawn, "CCSPlayerPawnBase", "m_flFlashMaxAlpha");
                }
                return;
            case "frozen":
                if (controller != null)
                    setPlayerFrozen(controller, Bool(value));
                return;
            case "noclip":
                if (controller != null)
                    setPlayerNoclip(controller, Bool(value));
                return;
            case "godmode":
                if (pawn != null)
                    pawn.TakesDamage = !Bool(value);
                return;
            case "voice flags":
                if (controller != null)
                    controller.VoiceFlags = (VoiceFlags)(uint)Math.Max(0, ToInt(value));
                return;
            case "muted":
                if (controller != null)
                    controller.VoiceFlags = Bool(value) ? (controller.VoiceFlags | VoiceFlags.Muted) : (controller.VoiceFlags & ~VoiceFlags.Muted);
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
        if (cachedGameRules == null || !cachedGameRules.IsValid)
            cachedGameRules = Utilities.FindAllEntitiesByDesignerName<CCSGameRulesProxy>("cs_gamerules").FirstOrDefault();
        return cachedGameRules?.GameRules;
    }

    public bool gameBool(string which)
    {
        var gr = gameRules();
        if (gr == null) return true;
        switch (which)
        {
            case "freeze": return gr.FreezePeriod;
            case "warmup": return gr.WarmupPeriod;
            case "bomb": return gr.BombPlanted;
            default: return gr.GamePaused;
        }
    }

    public int roundNumber()
    {
        var gr = gameRules();
        return gr != null ? gr.TotalRoundsPlayed : 0;
    }

    public double serverTime() => Server.CurrentTime;

    public double tickInterval() => Server.TickInterval;

    private static string? ColorCode(string name)
    {
        switch (name)
        {
            case "default": return ChatColors.Default.ToString();
            case "white": return ChatColors.White.ToString();
            case "darkred": return ChatColors.DarkRed.ToString();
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

    public bool playerInGroup(object? player, string group)
    {
        return player is CCSPlayerController p && p.IsValid && AdminManager.PlayerInGroup(p, group);
    }

    public bool playerCanTarget(object? admin, object? target)
    {
        return admin is CCSPlayerController a && a.IsValid && target is CCSPlayerController t && t.IsValid && AdminManager.CanPlayerTarget(a, t);
    }

    public double playerImmunity(object? player)
    {
        return player is CCSPlayerController p && p.IsValid ? AdminManager.GetPlayerImmunity(p) : 0;
    }

    public bool playerHasWeapon(object? player, string weaponName)
    {
        var p = toController(player);
        var weapons = p?.PlayerPawn?.Value?.WeaponServices?.MyWeapons;
        if (weapons == null) return false;
        foreach (var h in weapons)
        {
            var w = h.Value;
            if (w != null && w.IsValid && w.DesignerName.Contains(weaponName, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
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
            case "duck": case "crouch": flag = PlayerButtons.Duck; break;
            case "forward": flag = PlayerButtons.Forward; break;
            case "back": flag = PlayerButtons.Back; break;
            case "use": flag = PlayerButtons.Use; break;
            case "left": case "moveleft": flag = PlayerButtons.Moveleft; break;
            case "right": case "moveright": flag = PlayerButtons.Moveright; break;
            case "reload": flag = PlayerButtons.Reload; break;
            case "speed": case "walk": case "shift": flag = PlayerButtons.Speed; break;
            case "score": case "scoreboard": flag = PlayerButtons.Scoreboard; break;
            case "inspect": flag = PlayerButtons.Inspect; break;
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

    public bool playerHuman(object? player)
    {
        return player is CCSPlayerController p && p.IsValid && !p.IsBot && !p.IsHLTV;
    }

    public bool playerFrozen(object? player)
    {
        var pw = toPawn(player);
        return pw != null && pw.IsValid && (pw.MoveType == MoveType_t.MOVETYPE_NONE || ((PlayerFlags)pw.Flags & PlayerFlags.FL_FROZEN) != 0);
    }

    public bool playerScoped(object? player)
    {
        var pw = toPawn(player);
        return pw != null && pw.IsValid && pw.IsScoped;
    }

    public bool playerDucking(object? player)
    {
        var pw = toPawn(player);
        return pw != null && pw.IsValid && ((PlayerFlags)pw.Flags & PlayerFlags.FL_DUCKING) != 0;
    }

    public bool playerOnGround(object? player)
    {
        var pw = toPawn(player);
        return pw != null && pw.IsValid && ((PlayerFlags)pw.Flags & PlayerFlags.FL_ONGROUND) != 0;
    }

    public bool playerInBuyzone(object? player)
    {
        var pw = toPawn(player);
        return pw != null && pw.IsValid && pw.InBuyZone;
    }

    public bool playerMuted(object? player)
    {
        var p = toController(player);
        return p != null && p.IsValid && (p.VoiceFlags & VoiceFlags.Muted) != 0;
    }

    public bool playerGagged(object? player)
    {
        var p = toController(player);
        return p != null && p.IsValid && gaggedPlayers.Contains(p.SteamID);
    }

    private static int FindPossessive(string s)
    {
        int brace = 0, paren = 0;
        bool str = false;
        int last = -1;
        for (int i = 0; i + 1 < s.Length; i++)
        {
            char c = s[i];
            if (c == '"') str = !str;
            else if (!str && c == '{') brace++;
            else if (!str && c == '}') brace--;
            else if (!str && c == '(') paren++;
            else if (!str && c == ')') paren--;
            else if (!str && brace == 0 && paren == 0 && c == '\'' && s[i + 1] == 's' && (i + 2 >= s.Length || s[i + 2] == ' '))
                last = i;
        }
        return last;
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

#pragma warning disable CS0618
        VirtualFunctions.CBaseEntity_TakeDamageOldFunc.Invoke(target.Pawn.Value, damageInfo, damageResult);
#pragma warning restore CS0618

        Marshal.FreeHGlobal(ptrInfo);
        Marshal.FreeHGlobal(ptrResult);
    }
}
