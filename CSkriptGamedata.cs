using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Memory;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace CSkript;

public sealed class GamedataEntry
{
    public string? WindowsSig;
    public string? LinuxSig;
    public int? WindowsOffset;
    public int? LinuxOffset;
}

public partial class CSkript
{
    private string gamedataDir => Path.Combine(ModuleDirectory, "gamedata");
    private readonly Dictionary<string, GamedataEntry> customGamedata = new(StringComparer.OrdinalIgnoreCase);

    private void loadAllGamedata()
    {
        customGamedata.Clear();
        if (!Directory.Exists(gamedataDir)) return;
        foreach (var file in Directory.EnumerateFiles(gamedataDir, "*.json", SearchOption.AllDirectories))
            loadGamedataFile(file);
    }

    private void loadGamedataFile(string path)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return;
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Object) continue;
                var entry = customGamedata.TryGetValue(prop.Name, out var ex) ? ex : new GamedataEntry();
                if (prop.Value.TryGetProperty("signatures", out var sigs) && sigs.ValueKind == JsonValueKind.Object)
                {
                    if (sigs.TryGetProperty("windows", out var ws) && ws.ValueKind == JsonValueKind.String)
                        entry.WindowsSig = ws.GetString();
                    if (sigs.TryGetProperty("linux", out var ls) && ls.ValueKind == JsonValueKind.String)
                        entry.LinuxSig = ls.GetString();
                }
                if (prop.Value.TryGetProperty("offsets", out var offs) && offs.ValueKind == JsonValueKind.Object)
                {
                    if (offs.TryGetProperty("windows", out var wo) && wo.TryGetInt32(out int wi))
                        entry.WindowsOffset = wi;
                    if (offs.TryGetProperty("linux", out var lo) && lo.TryGetInt32(out int li))
                        entry.LinuxOffset = li;
                }
                customGamedata[prop.Name] = entry;
            }
        }
        catch (Exception e)
        {
            Console.WriteLine($"CSkript gamedata load error ({Path.GetFileName(path)}): {e.Message}");
        }
    }

    public string getGamedataSignature(string name)
    {
        bool win = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        if (customGamedata.TryGetValue(name, out var entry))
        {
            string? sig = win ? entry.WindowsSig : entry.LinuxSig;
            if (!string.IsNullOrEmpty(sig)) return sig;
        }
        try { return GameData.GetSignature(name) ?? ""; }
        catch { return ""; }
    }

    public int getGamedataOffset(string name)
    {
        if (int.TryParse(name, out int direct)) return direct;
        bool win = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        if (customGamedata.TryGetValue(name, out var entry))
        {
            int? off = win ? entry.WindowsOffset : entry.LinuxOffset;
            if (off.HasValue) return off.Value;
        }
        try { return GameData.GetOffset(name); }
        catch { return -1; }
    }

    public int getSchemaOffsetVal(string cls, string field)
    {
        try { return Schema.GetSchemaOffset(cls, field); }
        catch { return -1; }
    }

    private nint resolvePtr(object? target)
    {
        if (target == null) return nint.Zero;
        if (target is nint ptr) return ptr;
        if (target is NativeObject native) return native.Handle;
        var ent = toEntity(target);
        if (ent != null && ent.IsValid) return ent.Handle;
        if (target is double d) return (nint)(long)d;
        if (target is long l) return (nint)l;
        if (target is int i) return (nint)i;
        return nint.Zero;
    }

    public object? readMemVal(string type, object? target, int offset)
    {
        nint ptr = resolvePtr(target);
        if (ptr == nint.Zero || offset < 0) return null;
        nint addr = ptr + offset;
        switch (type.ToLower())
        {
            case "byte": return (double)Marshal.ReadByte(addr);
            case "bool": return Marshal.ReadByte(addr) != 0;
            case "short": case "int16": return (double)Marshal.ReadInt16(addr);
            case "int": case "int32": return (double)Marshal.ReadInt32(addr);
            case "uint": case "uint32": return (double)(uint)Marshal.ReadInt32(addr);
            case "long": case "int64": return (double)Marshal.ReadInt64(addr);
            case "float": return (double)BitConverter.Int32BitsToSingle(Marshal.ReadInt32(addr));
            case "double": return BitConverter.Int64BitsToDouble(Marshal.ReadInt64(addr));
            case "ptr": case "handle": return Marshal.ReadIntPtr(addr);
            default: return null;
        }
    }

    private void doLoadGamedata(string rest, ScriptContext context)
    {
        string name = Str(eval(rest.Trim(), context)).Trim();
        if (string.IsNullOrEmpty(name)) { loadAllGamedata(); return; }
        string safe = Path.GetFileName(name);
        if (!safe.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) safe += ".json";
        string full = Path.Combine(gamedataDir, safe);
        if (!File.Exists(full))
            throw new Exception($"gamedata file not found: {safe}");
        loadGamedataFile(full);
    }

    private void doWriteMem(string rest, ScriptContext context)
    {
        string body = rest.Trim();
        if (body.ToLower().StartsWith("mem ")) body = body.Substring(4).Trim();
        var (beforeOff, offExpr) = SplitFirst(body, " offset ");
        if (offExpr == null) throw new Exception("usage: write mem <type> <value> to <entity> offset <offset>");
        var (typeAndVal, targetExpr) = SplitFirst(beforeOff, " to ");
        if (targetExpr == null) throw new Exception("usage: write mem <type> <value> to <entity> offset <offset>");
        int sp = typeAndVal.Trim().IndexOf(' ');
        if (sp < 0) throw new Exception("usage: write mem <type> <value> to <entity> offset <offset>");
        string type = typeAndVal.Trim().Substring(0, sp).ToLower();
        string valExpr = typeAndVal.Trim().Substring(sp + 1).Trim();

        nint ptr = resolvePtr(eval(targetExpr, context));
        int offset = ToInt(eval(offExpr, context));
        if (ptr == nint.Zero || offset < 0) return;
        object? val = eval(valExpr, context);
        nint addr = ptr + offset;

        switch (type)
        {
            case "byte": Marshal.WriteByte(addr, (byte)Math.Clamp(ToInt(val), 0, 255)); break;
            case "bool": Marshal.WriteByte(addr, Bool(val) ? (byte)1 : (byte)0); break;
            case "short": case "int16": Marshal.WriteInt16(addr, (short)ToInt(val)); break;
            case "int": case "int32": Marshal.WriteInt32(addr, ToInt(val)); break;
            case "uint": case "uint32": Marshal.WriteInt32(addr, (int)(uint)Num(val)); break;
            case "long": case "int64": Marshal.WriteInt64(addr, (long)Num(val)); break;
            case "float": Marshal.WriteInt32(addr, BitConverter.SingleToInt32Bits((float)Num(val))); break;
            case "double": Marshal.WriteInt64(addr, BitConverter.DoubleToInt64Bits(Num(val))); break;
            case "ptr": case "handle": Marshal.WriteIntPtr(addr, resolvePtr(val)); break;
            default: throw new Exception($"unknown memory type '{type}'");
        }
    }

    private nint toNativeArg(object? v)
    {
        if (v == null) return nint.Zero;
        if (v is nint p) return p;
        if (v is NativeObject no) return no.Handle;
        if (v is bool b) return b ? 1 : 0;
        if (v is int i) return i;
        if (v is long l) return (nint)l;
        if (v is double d) return (nint)(long)d;
        return nint.Zero;
    }

    private void doCallGamedata(string body, ScriptContext context)
    {
        string? intoVar = null;
        var (beforeInto, intoPart) = SplitFirst(body, " into ");
        if (intoPart != null)
        {
            body = beforeInto;
            intoVar = intoPart.Trim();
        }

        List<nint> args = new();
        var (nameExpr, withPart) = SplitFirst(body, " with ");
        if (withPart != null)
        {
            body = nameExpr;
            foreach (var a in SplitCommas(withPart))
                args.Add(toNativeArg(eval(a, context)));
        }

        string key = Str(eval(body.Trim(), context));
        string sig = getGamedataSignature(key);
        if (string.IsNullOrEmpty(sig))
            throw new Exception($"gamedata signature not found: {key}");

        nint ret = nint.Zero;
        if (intoVar != null)
        {
            ret = args.Count switch
            {
                0 => new MemoryFunctionWithReturn<nint>(sig).Invoke(),
                1 => new MemoryFunctionWithReturn<nint, nint>(sig).Invoke(args[0]),
                2 => new MemoryFunctionWithReturn<nint, nint, nint>(sig).Invoke(args[0], args[1]),
                3 => new MemoryFunctionWithReturn<nint, nint, nint, nint>(sig).Invoke(args[0], args[1], args[2]),
                4 => new MemoryFunctionWithReturn<nint, nint, nint, nint, nint>(sig).Invoke(args[0], args[1], args[2], args[3]),
                _ => throw new Exception("call gamedata supports up to 4 arguments")
            };
            setVar(intoVar, ret, context);
            return;
        }

        switch (args.Count)
        {
            case 0: new MemoryFunctionVoid(sig).Invoke(); break;
            case 1: new MemoryFunctionVoid<nint>(sig).Invoke(args[0]); break;
            case 2: new MemoryFunctionVoid<nint, nint>(sig).Invoke(args[0], args[1]); break;
            case 3: new MemoryFunctionVoid<nint, nint, nint>(sig).Invoke(args[0], args[1], args[2]); break;
            case 4: new MemoryFunctionVoid<nint, nint, nint, nint>(sig).Invoke(args[0], args[1], args[2], args[3]); break;
            default: throw new Exception("call gamedata supports up to 4 arguments");
        }
    }

    private void doCallVFunc(string body, ScriptContext context)
    {
        string? intoVar = null;
        var (beforeInto, intoPart) = SplitFirst(body, " into ");
        if (intoPart != null)
        {
            body = beforeInto;
            intoVar = intoPart.Trim();
        }

        List<nint> args = new();
        var (beforeWith, withPart) = SplitFirst(body, " with ");
        if (withPart != null)
        {
            body = beforeWith;
            foreach (var a in SplitCommas(withPart))
                args.Add(toNativeArg(eval(a, context)));
        }

        var (offExpr, onExpr) = SplitFirst(body, " on ");
        if (onExpr == null) throw new Exception("usage: call vfunc <offset|name> on <entity> [with ...] [into {<var>}]");

        object? offVal = eval(offExpr.Trim(), context);
        int offset = offVal is double || offVal is int || offVal is long ? ToInt(offVal) : getGamedataOffset(Str(offVal));
        if (offset < 0) throw new Exception($"gamedata offset not found: {Str(offVal)}");

        nint self = resolvePtr(eval(onExpr.Trim(), context));
        if (self == nint.Zero) return;

        if (intoVar != null)
        {
            nint ret = args.Count switch
            {
                0 => VirtualFunction.Create<nint, nint>(self, offset)(self),
                1 => VirtualFunction.Create<nint, nint, nint>(self, offset)(self, args[0]),
                2 => VirtualFunction.Create<nint, nint, nint, nint>(self, offset)(self, args[0], args[1]),
                3 => VirtualFunction.Create<nint, nint, nint, nint, nint>(self, offset)(self, args[0], args[1], args[2]),
                _ => throw new Exception("call vfunc supports up to 3 extra arguments")
            };
            setVar(intoVar, ret, context);
            return;
        }

        switch (args.Count)
        {
            case 0: VirtualFunction.CreateVoid<nint>(self, offset)(self); break;
            case 1: VirtualFunction.CreateVoid<nint, nint>(self, offset)(self, args[0]); break;
            case 2: VirtualFunction.CreateVoid<nint, nint, nint>(self, offset)(self, args[0], args[1]); break;
            case 3: VirtualFunction.CreateVoid<nint, nint, nint, nint>(self, offset)(self, args[0], args[1], args[2]); break;
            default: throw new Exception("call vfunc supports up to 3 extra arguments");
        }
    }
}
