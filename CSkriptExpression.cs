using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace CSkript;

public abstract class ExprNode
{
    public abstract object? Eval(CSkript plugin, ScriptContext ctx);
}

public partial class CSkript
{
    private readonly Dictionary<string, ExprNode> exprCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ExprNode> templateCache = new(StringComparer.Ordinal);

    public ExprNode compileExpr(string expr)
    {
        if (exprCache.TryGetValue(expr, out var cached))
            return cached;

        if (exprCache.Count > 4096)
            exprCache.Clear();

        var node = new ExprCompiler(this, expr).Compile();
        exprCache[expr] = node;
        return node;
    }

    public ExprNode compileTemplate(string text)
    {
        if (templateCache.TryGetValue(text, out var cached))
            return cached;

        if (templateCache.Count > 4096)
            templateCache.Clear();

        var node = ExprCompiler.CompileTemplate(this, text);
        templateCache[text] = node;
        return node;
    }

    private sealed class ConstNode : ExprNode
    {
        public static readonly ConstNode Null = new(null);
        public static readonly ConstNode True = new(true);
        public static readonly ConstNode False = new(false);

        public readonly object? Value;
        public ConstNode(object? value) { Value = value; }
        public override object? Eval(CSkript plugin, ScriptContext ctx) => Value;
    }

    private sealed class TemplateNode : ExprNode
    {
        private readonly (string? literal, ExprNode? expr)[] parts;
        public TemplateNode((string? literal, ExprNode? expr)[] parts) { this.parts = parts; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                var part = parts[i];
                if (part.literal != null)
                {
                    sb.Append(part.literal);
                    continue;
                }
                try
                {
                    sb.Append(Str(part.expr!.Eval(plugin, ctx)));
                }
                catch
                {
                    sb.Append("<err>");
                }
            }
            return sb.ToString();
        }
    }

    private enum VarScope { Local, Mem, Global, Option, LocalList, MemList, GlobalList }

    private sealed class StaticVarNode : ExprNode
    {
        private readonly VarScope scope;
        private readonly string key;

        public StaticVarNode(string rawKey)
        {
            if (rawKey.StartsWith("@"))
            {
                scope = VarScope.Option;
                key = rawKey.Substring(1);
            }
            else if (rawKey.EndsWith("::*"))
            {
                string prefix = rawKey.Substring(0, rawKey.Length - 1);
                if (rawKey.StartsWith("_")) scope = VarScope.LocalList;
                else if (rawKey.StartsWith("-")) scope = VarScope.MemList;
                else scope = VarScope.GlobalList;
                key = prefix;
            }
            else
            {
                if (rawKey.StartsWith("_")) scope = VarScope.Local;
                else if (rawKey.StartsWith("-")) scope = VarScope.Mem;
                else scope = VarScope.Global;
                key = rawKey;
            }
        }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            switch (scope)
            {
                case VarScope.Option: return plugin.resolveOption(key, ctx);
                case VarScope.Local: return ctx.Locals.TryGetValue(key, out var lv) ? lv : null;
                case VarScope.Mem: return plugin.mem.TryGetValue(key, out var mv) ? mv : null;
                case VarScope.Global: return plugin.globals.TryGetValue(key, out var gv) ? gv : null;
                case VarScope.LocalList: return new ListView(ctx.Locals, key);
                case VarScope.MemList: return new ListView(plugin.mem, key);
                default: return new ListView(plugin.globals, key);
            }
        }
    }

    private sealed class DynamicVarNode : ExprNode
    {
        private readonly ExprNode keyExpr;
        public DynamicVarNode(ExprNode keyExpr) { this.keyExpr = keyExpr; }
        public override object? Eval(CSkript plugin, ScriptContext ctx) => plugin.getVar(Str(keyExpr.Eval(plugin, ctx)), ctx);
    }

    private sealed class TernaryNode : ExprNode
    {
        private readonly ExprNode cond, whenTrue;
        private readonly ExprNode? whenFalse;

        public TernaryNode(ExprNode cond, ExprNode whenTrue, ExprNode? whenFalse)
        {
            this.cond = cond;
            this.whenTrue = whenTrue;
            this.whenFalse = whenFalse;
        }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            if (Bool(cond.Eval(plugin, ctx)))
                return whenTrue.Eval(plugin, ctx);
            return whenFalse != null ? whenFalse.Eval(plugin, ctx) : null;
        }
    }

    private sealed class OrNode : ExprNode
    {
        private readonly ExprNode left, right;
        public OrNode(ExprNode left, ExprNode right) { this.left = left; this.right = right; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            if (Bool(left.Eval(plugin, ctx)))
                return true;
            return Bool(right.Eval(plugin, ctx));
        }
    }

    private sealed class AndNode : ExprNode
    {
        private readonly ExprNode left, right;
        public AndNode(ExprNode left, ExprNode right) { this.left = left; this.right = right; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            if (!Bool(left.Eval(plugin, ctx)))
                return false;
            return Bool(right.Eval(plugin, ctx));
        }
    }

    private sealed class NotNode : ExprNode
    {
        private readonly ExprNode inner;
        public NotNode(ExprNode inner) { this.inner = inner; }
        public override object? Eval(CSkript plugin, ScriptContext ctx) => !Bool(inner.Eval(plugin, ctx));
    }

    private sealed class ExistsNode : ExprNode
    {
        private readonly ExprNode target;
        private readonly bool neg;
        public ExistsNode(ExprNode target, bool neg) { this.target = target; this.neg = neg; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            var left = target.Eval(plugin, ctx);
            bool r = left is ListView lv ? lv.Count > 0 : left is RegistryCollection rc ? rc.Count > 0 : left != null;
            return neg ? !r : r;
        }
    }

    private sealed class HoldingNode : ExprNode
    {
        private readonly ExprNode target;
        private readonly string button;
        private readonly bool neg;
        public HoldingNode(ExprNode target, string button, bool neg) { this.target = target; this.button = button; this.neg = neg; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            bool r = plugin.playerHolding(target.Eval(plugin, ctx), button);
            return neg ? !r : r;
        }
    }

    private struct SubjectPred
    {
        public bool IsOr;
        public bool Neg;
        public BoolPredKind Kind;
        public ExprNode? Right;
        public string? StrArg;
    }

    private sealed class SubjectChainNode : ExprNode
    {
        private readonly ExprNode subject;
        private readonly SubjectPred[] preds;

        public SubjectChainNode(ExprNode subject, SubjectPred[] preds)
        {
            this.subject = subject;
            this.preds = preds;
        }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            var subj = subject.Eval(plugin, ctx);
            bool groupVal = evalPred(plugin, ctx, subj, preds[0]);
            for (int i = 1; i < preds.Length; i++)
            {
                var pr = preds[i];
                if (pr.IsOr)
                {
                    if (groupVal) return true;
                    groupVal = evalPred(plugin, ctx, subj, pr);
                }
                else
                {
                    if (groupVal)
                        groupVal = evalPred(plugin, ctx, subj, pr);
                }
            }
            return groupVal;
        }

        private static bool evalPred(CSkript plugin, ScriptContext ctx, object? subj, SubjectPred pr)
        {
            bool r;
            switch (pr.Kind)
            {
                case BoolPredKind.Holding: r = plugin.playerHolding(subj, pr.StrArg!); break;
                case BoolPredKind.InGroup: r = plugin.playerInGroup(subj, Str(pr.Right!.Eval(plugin, ctx))); break;
                case BoolPredKind.InAir: r = !plugin.playerOnGround(subj); break;
                case BoolPredKind.InBuyzone: r = plugin.playerInBuyzone(subj); break;
                case BoolPredKind.OnGround: r = plugin.playerOnGround(subj); break;
                case BoolPredKind.State: r = stateCheck(plugin, subj, pr.StrArg!); break;
                default: r = false; break;
            }
            return pr.Neg ? !r : r;
        }
    }

    private enum BoolPredKind { Holding, InGroup, InAir, InBuyzone, OnGround, State, Equal, Contains, HasPerm, HasWeapon, CanTarget, StartsWith, EndsWith }

    private sealed class BoolPredNode : ExprNode
    {
        private readonly BoolPredKind kind;
        private readonly ExprNode left;
        private readonly ExprNode? right;
        private readonly string? strArg;
        private readonly bool neg;

        public BoolPredNode(BoolPredKind kind, ExprNode left, ExprNode? right, string? strArg, bool neg)
        {
            this.kind = kind;
            this.left = left;
            this.right = right;
            this.strArg = strArg;
            this.neg = neg;
        }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            var lv = left.Eval(plugin, ctx);
            bool r;
            switch (kind)
            {
                case BoolPredKind.InGroup: r = plugin.playerInGroup(lv, Str(right!.Eval(plugin, ctx))); break;
                case BoolPredKind.InAir: r = !plugin.playerOnGround(lv); break;
                case BoolPredKind.InBuyzone: r = plugin.playerInBuyzone(lv); break;
                case BoolPredKind.OnGround: r = plugin.playerOnGround(lv); break;
                case BoolPredKind.State: r = stateCheck(plugin, lv, strArg!); break;
                case BoolPredKind.Equal: r = equalValues(lv, right!.Eval(plugin, ctx)); break;
                case BoolPredKind.Contains: r = containsValue(lv, right!.Eval(plugin, ctx)); break;
                case BoolPredKind.HasPerm: r = plugin.playerHasPerm(lv, Str(right!.Eval(plugin, ctx))); break;
                case BoolPredKind.HasWeapon: r = plugin.playerHasWeapon(lv, Str(right!.Eval(plugin, ctx))); break;
                case BoolPredKind.CanTarget: r = plugin.playerCanTarget(lv, right!.Eval(plugin, ctx)); break;
                case BoolPredKind.StartsWith: r = Str(lv).StartsWith(Str(right!.Eval(plugin, ctx)), StringComparison.OrdinalIgnoreCase); break;
                case BoolPredKind.EndsWith: r = Str(lv).EndsWith(Str(right!.Eval(plugin, ctx)), StringComparison.OrdinalIgnoreCase); break;
                default: r = false; break;
            }
            return neg ? !r : r;
        }
    }

    private sealed class CompareOpNode : ExprNode
    {
        private readonly ExprNode left, right;
        private readonly string op;
        public CompareOpNode(ExprNode left, string op, ExprNode right) { this.left = left; this.op = op; this.right = right; }
        public override object? Eval(CSkript plugin, ScriptContext ctx) => compareValues(left.Eval(plugin, ctx), op, right.Eval(plugin, ctx));
    }

    private sealed class AddSubNode : ExprNode
    {
        private readonly ExprNode left, right;
        private readonly bool isAdd;
        public AddSubNode(ExprNode left, bool isAdd, ExprNode right) { this.left = left; this.isAdd = isAdd; this.right = right; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            var a = left.Eval(plugin, ctx);
            var b = right.Eval(plugin, ctx);
            return isAdd ? addValues(a, b) : subValues(a, b);
        }
    }

    private sealed class MulDivNode : ExprNode
    {
        private readonly ExprNode left, right;
        private readonly string op;
        public MulDivNode(ExprNode left, string op, ExprNode right) { this.left = left; this.op = op; this.right = right; }
        public override object? Eval(CSkript plugin, ScriptContext ctx) => mulValues(left.Eval(plugin, ctx), op, right.Eval(plugin, ctx));
    }

    private sealed class PowNode : ExprNode
    {
        private readonly ExprNode left, right;
        public PowNode(ExprNode left, ExprNode right) { this.left = left; this.right = right; }
        public override object? Eval(CSkript plugin, ScriptContext ctx) => Math.Pow(Num(left.Eval(plugin, ctx)), Num(right.Eval(plugin, ctx)));
    }

    private sealed class NegNode : ExprNode
    {
        private readonly ExprNode inner;
        public NegNode(ExprNode inner) { this.inner = inner; }
        public override object? Eval(CSkript plugin, ScriptContext ctx) => -Num(inner.Eval(plugin, ctx));
    }

    private sealed class PropertyChainNode : ExprNode
    {
        private readonly ExprNode target;
        private readonly string[] words;
        public PropertyChainNode(ExprNode target, string[] words) { this.target = target; this.words = words; }
        public override object? Eval(CSkript plugin, ScriptContext ctx) => plugin.getPropertyChain(target.Eval(plugin, ctx), words);
    }

    private enum CastKind { PlayerPawn, Player, Number, String }

    private sealed class CastNode : ExprNode
    {
        private readonly ExprNode target;
        private readonly CastKind kind;
        public CastNode(ExprNode target, CastKind kind) { this.target = target; this.kind = kind; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            var v = target.Eval(plugin, ctx);
            return kind switch
            {
                CastKind.PlayerPawn => v is CBaseEntity e ? e.As<CCSPlayerPawn>() : null,
                CastKind.Player => plugin.toController(v),
                CastKind.Number => Num(v),
                CastKind.String => Str(v),
                _ => v
            };
        }
    }

    private enum BuiltinKind
    {
        ServerTime, UnixTime, TickInterval, TickCount, EngineTime, FrameTime,
        FreezePeriod, WarmupPeriod, GamePaused, BombTimeLeft, BombPosition, BombPlanted,
        RoundNumber, TScore, CtScore, PlayerCount, AliveCount, TCount, CtCount,
        MapName, MaxPlayers, EntityCount, RandomVector
    }

    private sealed class BuiltinNode : ExprNode
    {
        private readonly BuiltinKind kind;
        public BuiltinNode(BuiltinKind kind) { this.kind = kind; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            return kind switch
            {
                BuiltinKind.ServerTime => plugin.serverTime(),
                BuiltinKind.UnixTime => plugin.unixTime(),
                BuiltinKind.TickInterval => plugin.tickInterval(),
                BuiltinKind.TickCount => (double)plugin.tickCount(),
                BuiltinKind.EngineTime => plugin.engineTime(),
                BuiltinKind.FrameTime => plugin.frameTime(),
                BuiltinKind.FreezePeriod => plugin.gameBool("freeze"),
                BuiltinKind.WarmupPeriod => plugin.gameBool("warmup"),
                BuiltinKind.GamePaused => plugin.gameBool("paused"),
                BuiltinKind.BombTimeLeft => plugin.bombTimeLeft(),
                BuiltinKind.BombPosition => plugin.bombPosition(),
                BuiltinKind.BombPlanted => plugin.gameBool("bomb"),
                BuiltinKind.RoundNumber => (double)plugin.roundNumber(),
                BuiltinKind.TScore => (double)plugin.teamScore(2),
                BuiltinKind.CtScore => (double)plugin.teamScore(3),
                BuiltinKind.PlayerCount => (double)plugin.playerCount(),
                BuiltinKind.AliveCount => (double)plugin.aliveCount(),
                BuiltinKind.TCount => (double)plugin.teamPlayerCount(2),
                BuiltinKind.CtCount => (double)plugin.teamPlayerCount(3),
                BuiltinKind.MapName => plugin.mapName(),
                BuiltinKind.MaxPlayers => (double)plugin.maxPlayers(),
                BuiltinKind.EntityCount => (double)plugin.entityCount(),
                BuiltinKind.RandomVector => plugin.randomUnitVec(),
                _ => null
            };
        }
    }

    private sealed class RandomPlayerNode : ExprNode
    {
        private readonly int teamFilter;
        private readonly bool aliveOnly;
        public RandomPlayerNode(int teamFilter, bool aliveOnly) { this.teamFilter = teamFilter; this.aliveOnly = aliveOnly; }
        public override object? Eval(CSkript plugin, ScriptContext ctx) => plugin.randomPlayer(teamFilter, aliveOnly);
    }

    private enum UnaryOpKind
    {
        EntityCountOf, ConVar, PlayerNamed, PlayerUserid, PlayerSlot, PlayerSteamId,
        NearestPlayer, ForwardVec, RightVec, UpVec, EyePos, Immunity,
        PendingExists, PendingWeapon, PendingInAir,
        Uppercase, Lowercase, Trim, SizeOf, LengthSquaredOf, LengthOf,
        WeaponFromHandle, EntityFromHandle, CreateEntity, CreateHudLayout, LoadJson, GamedataSig, GamedataOffset,
        FirstElementOf, LastElementOf, RandomElementOf
    }

    private sealed class UnaryOpNode : ExprNode
    {
        private readonly UnaryOpKind kind;
        private readonly ExprNode arg;
        public UnaryOpNode(UnaryOpKind kind, ExprNode arg) { this.kind = kind; this.arg = arg; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            var v = arg.Eval(plugin, ctx);
            switch (kind)
            {
                case UnaryOpKind.EntityCountOf: return (double)plugin.entityCount(Str(v));
                case UnaryOpKind.ConVar: return plugin.getConVarVal(Str(v));
                case UnaryOpKind.PlayerNamed: return plugin.findPlayerByName(Str(v));
                case UnaryOpKind.PlayerUserid: return Utilities.GetPlayerFromUserid(ToInt(v));
                case UnaryOpKind.PlayerSlot: return Utilities.GetPlayerFromSlot(ToInt(v));
                case UnaryOpKind.PlayerSteamId: return plugin.findPlayerBySteamId(Str(v));
                case UnaryOpKind.NearestPlayer: return plugin.nearestPlayerTo(v);
                case UnaryOpKind.ForwardVec: return plugin.forwardVectorOf(v);
                case UnaryOpKind.RightVec: return plugin.rightVectorOf(v);
                case UnaryOpKind.UpVec: return plugin.upVectorOf(v);
                case UnaryOpKind.EyePos: return plugin.eyePosOf(v);
                case UnaryOpKind.Immunity: return plugin.playerImmunity(v);
                case UnaryOpKind.PendingExists: return plugin.pendingExists(ToInt(v));
                case UnaryOpKind.PendingWeapon: return plugin.pendingWeapon(ToInt(v));
                case UnaryOpKind.PendingInAir: return plugin.pendingInAir(ToInt(v));
                case UnaryOpKind.Uppercase: return Str(v).ToUpper();
                case UnaryOpKind.Lowercase: return Str(v).ToLower();
                case UnaryOpKind.Trim: return Str(v).Trim();
                case UnaryOpKind.SizeOf: return (double)SizeOfVal(v);
                case UnaryOpKind.LengthSquaredOf: return (double)toVec3(v).LengthSquared();
                case UnaryOpKind.LengthOf: return v is Vector3 vec ? (double)vec.Length() : (double)SizeOfVal(v is string ? v : Str(v));
                case UnaryOpKind.WeaponFromHandle:
                {
                    var h = ToHandle(v);
                    return h != nint.Zero ? new CBasePlayerWeapon(h) : null;
                }
                case UnaryOpKind.EntityFromHandle:
                {
                    var h = ToHandle(v);
                    return h != nint.Zero ? new CBaseEntity(h) : null;
                }
                case UnaryOpKind.CreateEntity:
                {
                    string cls = Str(v);
                    if (string.IsNullOrEmpty(cls)) return null;
                    if (cls.Equals("custom_hud_layout", StringComparison.OrdinalIgnoreCase))
                        return Utilities.CreateEntityByName<CCSCustomHudLayout>(cls);
                    return Utilities.CreateEntityByName<CBaseEntity>(cls);
                }
                case UnaryOpKind.CreateHudLayout:
                {
                    string path = Str(v);
                    var layout = Utilities.CreateEntityByName<CCSCustomHudLayout>("custom_hud_layout");
                    if (layout == null || layout.Handle == nint.Zero) return null;
                    layout.StrLayout = path;
                    layout.DispatchSpawn();
                    return layout.IsValid ? layout : null;
                }
                case UnaryOpKind.LoadJson: return plugin.loadJsonData(Str(v));
                case UnaryOpKind.GamedataSig: return plugin.getGamedataSignature(Str(v));
                case UnaryOpKind.GamedataOffset: return (double)plugin.getGamedataOffset(Str(v));
                case UnaryOpKind.FirstElementOf: return plugin.listElement(v, 0);
                case UnaryOpKind.LastElementOf: return plugin.listElement(v, 1);
                case UnaryOpKind.RandomElementOf: return plugin.listElement(v, 2);
                default: return null;
            }
        }
    }

    private enum BinaryOpKind
    {
        ClientConVar, AngleFromTo, Reflect, Slide,
        RandomDouble, RandomInt, IndexOf, DistanceBetween, TraceFrom, Repeat
    }

    private sealed class BinaryOpNode : ExprNode
    {
        private readonly BinaryOpKind kind;
        private readonly ExprNode a, b;
        public BinaryOpNode(BinaryOpKind kind, ExprNode a, ExprNode b) { this.kind = kind; this.a = a; this.b = b; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            var va = a.Eval(plugin, ctx);
            var vb = b.Eval(plugin, ctx);
            switch (kind)
            {
                case BinaryOpKind.ClientConVar:
                {
                    var target = plugin.toController(vb);
                    return target != null && target.IsValid ? target.GetConVarValue(Str(va)) : "";
                }
                case BinaryOpKind.AngleFromTo: return plugin.angleFromTo(ToVec(va), ToVec(vb));
                case BinaryOpKind.Reflect:
                {
                    Vector3 v = ToVec(va);
                    Vector3 n = ToVec(vb);
                    if (n.LengthSquared() > 1e-8f) n = Vector3.Normalize(n);
                    return v - (2f * Vector3.Dot(v, n) * n);
                }
                case BinaryOpKind.Slide:
                {
                    Vector3 v = ToVec(va);
                    Vector3 n = ToVec(vb);
                    if (n.LengthSquared() > 1e-8f) n = Vector3.Normalize(n);
                    return v - (Vector3.Dot(v, n) * n);
                }
                case BinaryOpKind.RandomDouble: return plugin.randomDouble(Num(va), Num(vb));
                case BinaryOpKind.RandomInt: return plugin.randomInt(Num(va), Num(vb));
                case BinaryOpKind.IndexOf: return (double)Str(vb).IndexOf(Str(va), StringComparison.OrdinalIgnoreCase);
                case BinaryOpKind.DistanceBetween: return (double)Vector3.Distance(ToVec(va), ToVec(vb));
                case BinaryOpKind.TraceFrom: return plugin.rayTrace(ToVec(va), ToVec(vb));
                case BinaryOpKind.Repeat:
                {
                    string s = Str(va);
                    int n = Math.Clamp((int)Num(vb), 0, 1024);
                    if (n == 0 || s.Length == 0) return "";
                    if (s.Length == 1) return new string(s[0], n);
                    var sb = new StringBuilder(s.Length * n);
                    for (int i = 0; i < n; i++) sb.Append(s);
                    return sb.ToString();
                }
                default: return null;
            }
        }
    }

    private sealed class TraceNode : ExprNode
    {
        private readonly ExprNode a, b;
        private readonly ExprNode? ignoreExpr;
        public TraceNode(ExprNode a, ExprNode b, ExprNode? ignoreExpr) { this.a = a; this.b = b; this.ignoreExpr = ignoreExpr; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            var va = ToVec(a.Eval(plugin, ctx));
            var vb = ToVec(b.Eval(plugin, ctx));
            var ign = ignoreExpr != null ? plugin.toEntity(ignoreExpr.Eval(plugin, ctx)) : null;
            return plugin.rayTrace(va, vb, ign);
        }
    }

    private sealed class CooldownNode : ExprNode
    {
        private readonly ExprNode nameExpr;
        private readonly ExprNode? targetExpr;
        public CooldownNode(ExprNode nameExpr, ExprNode? targetExpr) { this.nameExpr = nameExpr; this.targetExpr = targetExpr; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
            => plugin.cooldownLeft(Str(nameExpr.Eval(plugin, ctx)), targetExpr?.Eval(plugin, ctx));
    }

    private sealed class CallScriptFuncNode : ExprNode
    {
        private readonly ExprNode nameExpr;
        private readonly ExprNode[] argExprs;
        public CallScriptFuncNode(ExprNode nameExpr, ExprNode[] argExprs) { this.nameExpr = nameExpr; this.argExprs = argExprs; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            string fnName = Str(nameExpr.Eval(plugin, ctx));
            var callArgs = new List<object?>(argExprs.Length);
            for (int i = 0; i < argExprs.Length; i++)
                callArgs.Add(argExprs[i].Eval(plugin, ctx));
            return plugin.invokeFunction(fnName, callArgs, ctx);
        }
    }

    private sealed class SchemaNode : ExprNode
    {
        private readonly string kind;
        private readonly ExprNode entExpr, clsExpr, fldExpr;
        public SchemaNode(string kind, ExprNode entExpr, ExprNode clsExpr, ExprNode fldExpr)
        {
            this.kind = kind;
            this.entExpr = entExpr;
            this.clsExpr = clsExpr;
            this.fldExpr = fldExpr;
        }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
            => plugin.getSchemaField(entExpr.Eval(plugin, ctx), kind, Str(clsExpr.Eval(plugin, ctx)), Str(fldExpr.Eval(plugin, ctx)));
    }

    private sealed class ArgNode : ExprNode
    {
        private readonly int index;
        private readonly string bindKey;
        public ArgNode(int index) { this.index = index; bindKey = $"arg {index}"; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            if (ctx.Binds.TryGetValue(bindKey, out var farg))
                return farg;
            return ctx.Command?.GetArg(index) ?? "";
        }
    }

    private sealed class ReplaceNode : ExprNode
    {
        private readonly ExprNode oldExpr, newExpr, srcExpr;
        public ReplaceNode(ExprNode oldExpr, ExprNode newExpr, ExprNode srcExpr) { this.oldExpr = oldExpr; this.newExpr = newExpr; this.srcExpr = srcExpr; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            string oldVal = Str(oldExpr.Eval(plugin, ctx));
            string newVal = Str(newExpr.Eval(plugin, ctx));
            string src = Str(srcExpr.Eval(plugin, ctx));
            return oldVal.Length > 0 ? src.Replace(oldVal, newVal, StringComparison.OrdinalIgnoreCase) : src;
        }
    }

    private sealed class JoinNode : ExprNode
    {
        private readonly ExprNode listExpr;
        private readonly ExprNode? sepExpr;
        public JoinNode(ExprNode listExpr, ExprNode? sepExpr) { this.listExpr = listExpr; this.sepExpr = sepExpr; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            var lv = listExpr.Eval(plugin, ctx);
            string sep = sepExpr != null ? Str(sepExpr.Eval(plugin, ctx)) : ", ";
            if (lv is ListView list)
                return string.Join(sep, list.Entries().Select(e => Str(e.value)));
            return Str(lv);
        }
    }

    private sealed class SubstringNode : ExprNode
    {
        private readonly ExprNode srcExpr, startExpr;
        private readonly ExprNode? endExpr;
        public SubstringNode(ExprNode srcExpr, ExprNode startExpr, ExprNode? endExpr) { this.srcExpr = srcExpr; this.startExpr = startExpr; this.endExpr = endExpr; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            string src = Str(srcExpr.Eval(plugin, ctx));
            int start = Math.Max(0, ToInt(startExpr.Eval(plugin, ctx)));
            if (endExpr != null)
            {
                int end = Math.Clamp(ToInt(endExpr.Eval(plugin, ctx)), start, src.Length);
                return start < src.Length ? src.Substring(start, end - start) : "";
            }
            return start < src.Length ? src.Substring(start) : "";
        }
    }

    private sealed class NormalizedVecNode : ExprNode
    {
        private readonly ExprNode[] args;
        public NormalizedVecNode(ExprNode[] args) { this.args = args; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            float x = args.Length > 0 ? (float)Num(args[0].Eval(plugin, ctx)) : 0f;
            float y = args.Length > 1 ? (float)Num(args[1].Eval(plugin, ctx)) : 0f;
            float z = args.Length > 2 ? (float)Num(args[2].Eval(plugin, ctx)) : 0f;
            var raw = new Vector3(x, y, z);
            return raw.LengthSquared() > 1e-8f ? Vector3.Normalize(raw) : Vector3.Zero;
        }
    }

    private sealed class MathFuncNode : ExprNode
    {
        private readonly string name;
        private readonly ExprNode[] args;
        public MathFuncNode(string name, ExprNode[] args) { this.name = name; this.args = args; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            object? v0 = args.Length > 0 ? args[0].Eval(plugin, ctx) : null;
            object? v1 = args.Length > 1 ? args[1].Eval(plugin, ctx) : null;
            object? v2 = args.Length > 2 ? args[2].Eval(plugin, ctx) : null;
            double a = args.Length > 0 ? Num(v0) : 0;
            double b = args.Length > 1 ? Num(v1) : 0;
            double c = args.Length > 2 ? Num(v2) : 0;
            switch (name)
            {
                case "number": return a;
                case "floor": return Math.Floor(a);
                case "ceil": return Math.Ceiling(a);
                case "abs": return Math.Abs(a);
                case "round": return Math.Round(a);
                case "sqrt": return Math.Sqrt(a);
                case "min": return Math.Min(a, b);
                case "max": return Math.Max(a, b);
                case "sin": return Math.Sin(a);
                case "cos": return Math.Cos(a);
                case "tan": return Math.Tan(a);
                case "asin": return Math.Asin(Math.Clamp(a, -1, 1));
                case "acos": return Math.Acos(Math.Clamp(a, -1, 1));
                case "atan2": return Math.Atan2(a, b);
                case "log": return Math.Log(a);
                case "exp": return Math.Exp(a);
                case "sign": return (double)Math.Sign(a);
                case "deg": return a * (180.0 / Math.PI);
                case "rad": return a * (Math.PI / 180.0);
                case "pow": return Math.Pow(a, b);
                case "clamp": return Math.Clamp(a, b, args.Length > 2 ? c : a);
                case "lerp":
                    if (args.Length >= 3 && v0 is Vector3 va && v1 is Vector3 vb)
                        return Vector3.Lerp(va, vb, (float)c);
                    return a + (b - a) * c;
                case "dot": return (double)Vector3.Dot(toVec3(v0), toVec3(v1));
                case "cross": return Vector3.Cross(toVec3(v0), toVec3(v1));
                case "vector": return new Vector3((float)a, (float)b, (float)c);
                case "angle": return new Ang((float)a, (float)b, (float)c);
                case "text": return Str(v0);
                case "schema_offset": return args.Length >= 2 ? (double)plugin.getSchemaOffsetVal(Str(v0), Str(args[1].Eval(plugin, ctx))) : -1.0;
                case "read_mem": return args.Length >= 3 ? plugin.readMemVal(Str(v0), args[1].Eval(plugin, ctx), ToInt(args[2].Eval(plugin, ctx))) : null;
                case "list":
                {
                    var lst = new List<object?>(args.Length);
                    for (int i = 0; i < args.Length; i++) lst.Add(args[i].Eval(plugin, ctx));
                    return lst;
                }
                case "map":
                {
                    var d = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i + 1 < args.Length; i += 2)
                        d[Str(args[i].Eval(plugin, ctx))] = args[i + 1].Eval(plugin, ctx);
                    return d;
                }
                case "get":
                {
                    if (v0 is List<object?> lst)
                    {
                        int idx = ToInt(v1);
                        return idx >= 0 && idx < lst.Count ? lst[idx] : null;
                    }
                    if (v0 is Dictionary<string, object?> dict)
                        return dict.TryGetValue(Str(v1), out var mv) ? mv : null;
                    if (v0 is ListView lv)
                    {
                        string k = Str(v1);
                        foreach (var (idx, val) in lv.Entries())
                            if (idx.Equals(k, StringComparison.OrdinalIgnoreCase)) return val;
                    }
                    return null;
                }
                default: return null;
            }
        }
    }

    private sealed class RegistryNode : ExprNode
    {
        private readonly string name;
        private readonly ExprNode? handleExpr;
        public RegistryNode(string name, ExprNode? handleExpr) { this.name = name; this.handleExpr = handleExpr; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            if (handleExpr != null)
                return plugin.registryGet(name, ToHandle(handleExpr.Eval(plugin, ctx)));
            return plugin.registryAll(name);
        }
    }

    private sealed class BindNode : ExprNode
    {
        private readonly string key;
        public BindNode(string key) { this.key = key; }
        public override object? Eval(CSkript plugin, ScriptContext ctx) => ctx.Binds.TryGetValue(key, out var val) ? val : null;
    }

    private sealed class PhraseNode : ExprNode
    {
        private readonly string phrase;
        private readonly bool isPlayer;
        public PhraseNode(string phrase, bool isPlayer) { this.phrase = phrase; this.isPlayer = isPlayer; }

        public override object? Eval(CSkript plugin, ScriptContext ctx)
        {
            if (ctx.Binds.TryGetValue(phrase, out var bind))
                return bind;
            if (isPlayer)
                return ctx.Player;
            return phrase;
        }
    }

    private static Vector3 toVec3(object? v) => v is Vector3 vec ? vec : Vector3.Zero;

    private static object? addValues(object? a, object? b)
    {
        if (a is Vector3 va && b is Vector3 vb) return va + vb;
        if (isNumericVal(a) && isNumericVal(b)) return Num(a) + Num(b);
        return Str(a) + Str(b);
    }

    private static object? subValues(object? a, object? b)
    {
        if (a is Vector3 va && b is Vector3 vb) return va - vb;
        return Num(a) - Num(b);
    }

    private static object? mulValues(object? a, string op, object? b)
    {
        if (op == "*")
        {
            if (a is Vector3 va && b is Vector3 vb) return va * vb;
            if (a is Vector3 v1) return v1 * (float)Num(b);
            if (b is Vector3 v2) return v2 * (float)Num(a);
            return Num(a) * Num(b);
        }
        double x = Num(a), y = Num(b);
        if (op == "/") return y != 0 ? x / y : 0;
        return y != 0 ? x % y : 0;
    }

    private static bool stateCheck(CSkript plugin, object? v, string state)
    {
        switch (state)
        {
            case "valid": return plugin.isValidVal(v);
            case "set": return IsSetVal(v);
            case "null": return !IsSetVal(v);
            case "true": return Bool(v);
            case "false": return !Bool(v);
            case "dead": return plugin.playerDead(v);
            case "alive": return v is CCSPlayerController p && p.IsValid && p.PawnIsAlive;
            case "connected": return plugin.playerConnected(v);
            case "bot": return plugin.playerBot(v);
            case "human": return plugin.playerHuman(v);
            case "frozen": return plugin.playerFrozen(v);
            case "scoped": return plugin.playerScoped(v);
            case "ducking": return plugin.playerDucking(v);
            case "muted": return plugin.playerMuted(v);
            case "gagged": return plugin.playerGagged(v);
            case "glowing": return plugin.playerIsGlowing(v);
            case "hidden": return plugin.playerIsHidden(v);
            case "active": return Num(v) > 0;
            case "ready": return Num(v) <= 0;
            case "empty": return v == null || (v is ListView l && l.Count == 0) || (v is string s && s.Length == 0);
            case "number": case "numeric": return isNumericVal(v);
            default: return equalValues(v, state);
        }
    }

    private static bool isNumericVal(object? v)
    {
        if (v is double || v is float || v is int || v is nint) return true;
        return v is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
    }

    private static bool equalValues(object? a, object? b)
    {
        if (a is CCSPlayerController pa && b is CCSPlayerController pb) return pa.Slot == pb.Slot;
        if (a is nint ha && b is nint hb) return ha == hb;
        if (isNumericVal(a) && isNumericVal(b)) return Math.Abs(Num(a) - Num(b)) < 1e-9;
        return string.Equals(Str(a), Str(b), StringComparison.OrdinalIgnoreCase);
    }

    private static object compareValues(object? a, string op, object? b)
    {
        if (op == "==" || op == "=") return equalValues(a, b);
        if (op == "!=" || op == "<>") return !equalValues(a, b);
        double x = Num(a), y = Num(b);
        if (op == ">") return x > y;
        if (op == "<") return x < y;
        if (op == ">=") return x >= y;
        if (op == "<=") return x <= y;
        return false;
    }

    private static bool containsValue(object? a, object? b)
    {
        if (a is ListView lv) return lv.Entries().Any(e => equalValues(e.value, b));
        if (a is List<object?> lst) return lst.Any(e => equalValues(e, b));
        if (a is Dictionary<string, object?> dict) return dict.ContainsKey(Str(b));
        return Str(a).Contains(Str(b), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class ExprCompiler
    {
        private enum TT { Num, Str, Var, Word, Op, LP, RP, Comma, Poss, End }
        private struct Tok
        {
            public TT t;
            public string s;
            public double n;
        }

        private readonly CSkript plugin;
        private readonly List<Tok> toks = new();
        private int p;

        public ExprCompiler(CSkript plugin, string text)
        {
            this.plugin = plugin;
            lex(text);
        }

        public static ExprNode CompileTemplate(CSkript plugin, string s)
        {
            if (s.IndexOf('%') < 0 && s.IndexOf('{') < 0)
                return new ConstNode(s);

            var parts = new List<(string? literal, ExprNode? expr)>();
            var lit = new StringBuilder();
            int i = 0;

            while (i < s.Length)
            {
                char c = s[i];
                if (c == '%')
                {
                    if (i + 1 < s.Length && s[i + 1] == '%')
                    {
                        lit.Append('%');
                        i += 2;
                        continue;
                    }
                    int end = i + 1;
                    while (end < s.Length && s[end] != '%')
                        end++;
                    if (end >= s.Length)
                    {
                        lit.Append(c);
                        i++;
                        continue;
                    }
                    if (lit.Length > 0)
                    {
                        parts.Add((lit.ToString(), null));
                        lit.Clear();
                    }
                    string inner = s.Substring(i + 1, end - i - 1);
                    parts.Add((null, plugin.compileExpr(inner)));
                    i = end + 1;
                    continue;
                }
                if (c == '{')
                {
                    int depth = 1;
                    int end = i + 1;
                    while (end < s.Length && depth > 0)
                    {
                        if (s[end] == '{')
                        {
                            depth++;
                        }
                        else if (s[end] == '}')
                        {
                            depth--;
                            if (depth == 0)
                                break;
                        }
                        end++;
                    }
                    if (end >= s.Length)
                    {
                        lit.Append(c);
                        i++;
                        continue;
                    }
                    if (lit.Length > 0)
                    {
                        parts.Add((lit.ToString(), null));
                        lit.Clear();
                    }
                    string inner = s.Substring(i + 1, end - i - 1);
                    parts.Add((null, compileVar(plugin, inner)));
                    i = end + 1;
                    continue;
                }
                lit.Append(c);
                i++;
            }

            if (lit.Length > 0)
                parts.Add((lit.ToString(), null));

            if (parts.Count == 1 && parts[0].literal != null)
                return new ConstNode(parts[0].literal);

            return new TemplateNode(parts.ToArray());
        }

        private static ExprNode compileVar(CSkript plugin, string raw)
        {
            if (raw.IndexOf('%') < 0 && raw.IndexOf('{') < 0)
                return new StaticVarNode(raw);
            return new DynamicVarNode(CompileTemplate(plugin, raw));
        }

        private void lex(string s)
        {
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }
                if (c == '"')
                {
                    int j = i + 1;
                    var sb = new StringBuilder();
                    while (j < s.Length && s[j] != '"')
                    {
                        if (s[j] == '%')
                        {
                            int end = j + 1;
                            while (end < s.Length && s[end] != '%') end++;
                            if (end < s.Length)
                            {
                                sb.Append(s, j, end - j + 1);
                                j = end + 1;
                                continue;
                            }
                        }
                        sb.Append(s[j++]);
                    }
                    toks.Add(new Tok { t = TT.Str, s = sb.ToString() });
                    i = j + 1;
                    continue;
                }
                if (c == '{')
                {
                    int depth = 1, j = i + 1;
                    var sb = new StringBuilder();
                    while (j < s.Length && depth > 0)
                    {
                        if (s[j] == '{')
                        {
                            depth++;
                        }
                        else if (s[j] == '}')
                        {
                            depth--;
                            if (depth == 0)
                                break;
                        }
                        sb.Append(s[j++]);
                    }
                    toks.Add(new Tok { t = TT.Var, s = sb.ToString() });
                    i = j + 1;
                    continue;
                }
                if (c == '\'' && i + 1 < s.Length && s[i + 1] == 's' && (i + 2 >= s.Length || !char.IsLetterOrDigit(s[i + 2])))
                {
                    toks.Add(new Tok { t = TT.Poss, s = "" });
                    i += 2;
                    continue;
                }
                if (c == '(')
                {
                    toks.Add(new Tok { t = TT.LP, s = "" });
                    i++;
                    continue;
                }
                if (c == ')')
                {
                    toks.Add(new Tok { t = TT.RP, s = "" });
                    i++;
                    continue;
                }
                if (c == ',')
                {
                    toks.Add(new Tok { t = TT.Comma, s = "" });
                    i++;
                    continue;
                }
                if (char.IsDigit(c) || (c == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1])))
                {
                    int j = i;
                    var sb = new StringBuilder();
                    while (j < s.Length && (char.IsDigit(s[j]) || s[j] == '.')) sb.Append(s[j++]);
                    double.TryParse(sb.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double num);
                    toks.Add(new Tok { t = TT.Num, n = num, s = "" });
                    i = j;
                    continue;
                }
                if (char.IsLetter(c) || c == '_')
                {
                    int j = i;
                    var sb = new StringBuilder();
                    while (j < s.Length)
                    {
                        char d = s[j];
                        if (char.IsLetterOrDigit(d) || d == '_')
                        {
                            sb.Append(d);
                            j++;
                        }
                        else if (d == '-' && j + 1 < s.Length && char.IsLetterOrDigit(s[j + 1]))
                        {
                            sb.Append(d);
                            j++;
                        }
                        else
                        {
                            break;
                        }
                    }
                    toks.Add(new Tok { t = TT.Word, s = sb.ToString() });
                    i = j;
                    continue;
                }
                if (i + 1 < s.Length)
                {
                    char n = s[i + 1];
                    if ((c == '>' && n == '=') || (c == '<' && (n == '=' || n == '>')) || (c == '=' && n == '=')
                        || (c == '!' && n == '=') || (c == '&' && n == '&') || (c == '|' && n == '|'))
                    {
                        toks.Add(new Tok { t = TT.Op, s = s.Substring(i, 2) });
                        i += 2;
                        continue;
                    }
                }
                if ("<>=+-*/%^".IndexOf(c) >= 0)
                {
                    toks.Add(new Tok { t = TT.Op, s = c.ToString() });
                    i++;
                    continue;
                }
                i++;
            }
        }

        private Tok cur => p < toks.Count ? toks[p] : new Tok { t = TT.End, s = "" };
        private Tok peek(int n) => p + n < toks.Count ? toks[p + n] : new Tok { t = TT.End, s = "" };
        private bool isWord(string w) => cur.t == TT.Word && cur.s.Equals(w, StringComparison.OrdinalIgnoreCase);
        private bool isOp(string o) => cur.t == TT.Op && cur.s == o;

        private static readonly HashSet<string> Breakers = new(StringComparer.OrdinalIgnoreCase)
        {
            "is", "are", "not", "and", "or", "to", "with", "from", "of", "by", "mod",
            "if", "else", "then", "times", "exists", "exist", "contains", "does", "have", "has", "permission",
            "as", "between", "in", "can", "starts", "ends", "across", "along", "class", "field"
        };

        public ExprNode Compile() => toks.Count == 0 ? ConstNode.Null : parseTernary();

        private ExprNode parseTernary()
        {
            var value = parseOr();
            if (isWord("if"))
            {
                p++;
                var cond = parseOr();
                ExprNode? elseVal = null;
                if (isWord("else"))
                {
                    p++;
                    elseVal = parseOr();
                }
                return new TernaryNode(cond, value, elseVal);
            }
            return value;
        }

        private ExprNode parseOr()
        {
            var left = parseAnd();
            while (isWord("or") || isOp("||"))
            {
                p++;
                var right = parseAnd();
                left = new OrNode(left, right);
            }
            return left;
        }

        private ExprNode parseAnd()
        {
            var left = parseNot();
            while (isWord("and") || isOp("&&"))
            {
                p++;
                var right = parseNot();
                left = new AndNode(left, right);
            }
            return left;
        }

        private ExprNode parseNot()
        {
            if (isWord("not"))
            {
                p++;
                return new NotNode(parseNot());
            }
            return parseCompare();
        }

        private ExprNode parseCompare()
        {
            var left = parseAdd();

            if (cur.t == TT.Word && cur.s.Equals("exists", StringComparison.OrdinalIgnoreCase))
            {
                p++;
                return new ExistsNode(left, false);
            }

            if (cur.t == TT.Word && (cur.s.Equals("is", StringComparison.OrdinalIgnoreCase) || cur.s.Equals("are", StringComparison.OrdinalIgnoreCase)))
            {
                p++;
                bool neg = false;
                if (isWord("not"))
                {
                    p++;
                    neg = true;
                }

                if (tryParseSubjectPred(neg, false, out var firstPred))
                {
                    var preds = new List<SubjectPred> { firstPred };
                    while (isWord("and") || isOp("&&") || isWord("or") || isOp("||"))
                    {
                        bool isOr = isWord("or") || isOp("||");
                        int save = p;
                        p++;
                        bool nextNeg = false;
                        if (isWord("not"))
                        {
                            p++;
                            nextNeg = true;
                        }
                        if (tryParseSubjectPred(nextNeg, true, out var nextPred))
                        {
                            nextPred.IsOr = isOr;
                            preds.Add(nextPred);
                            continue;
                        }
                        p = save;
                        break;
                    }

                    if (preds.Count == 1)
                    {
                        var pr = preds[0];
                        if (pr.Kind == BoolPredKind.Holding)
                            return new HoldingNode(left, pr.StrArg!, pr.Neg);
                        return new BoolPredNode(pr.Kind, left, pr.Right, pr.StrArg, pr.Neg);
                    }
                    return new SubjectChainNode(left, preds.ToArray());
                }

                return new BoolPredNode(BoolPredKind.Equal, left, parseAdd(), null, neg);
            }

            if (cur.t == TT.Word && cur.s.Equals("does", StringComparison.OrdinalIgnoreCase))
            {
                p++;
                bool neg = false;
                if (isWord("not"))
                {
                    p++;
                    neg = true;
                }
                if (isWord("contain") || isWord("contains"))
                {
                    p++;
                    return new BoolPredNode(BoolPredKind.Contains, left, parseAdd(), null, neg);
                }
                if (isWord("exist") || isWord("exists"))
                {
                    p++;
                    return new ExistsNode(left, neg);
                }
                if (isWord("have"))
                {
                    p++;
                    if (isWord("permission"))
                    {
                        p++;
                        return new BoolPredNode(BoolPredKind.HasPerm, left, parseAdd(), null, neg);
                    }
                    if (isWord("weapon"))
                    {
                        p++;
                        return new BoolPredNode(BoolPredKind.HasWeapon, left, parseAdd(), null, neg);
                    }
                    return new BoolPredNode(BoolPredKind.HasPerm, left, parseAdd(), null, neg);
                }
                if (isWord("start") && peek(1).t == TT.Word && peek(1).s.Equals("with", StringComparison.OrdinalIgnoreCase))
                {
                    p += 2;
                    return new BoolPredNode(BoolPredKind.StartsWith, left, parseAdd(), null, neg);
                }
                if (isWord("end") && peek(1).t == TT.Word && peek(1).s.Equals("with", StringComparison.OrdinalIgnoreCase))
                {
                    p += 2;
                    return new BoolPredNode(BoolPredKind.EndsWith, left, parseAdd(), null, neg);
                }
                return neg ? ConstNode.True : ConstNode.False;
            }

            if (cur.t == TT.Word && cur.s.Equals("has", StringComparison.OrdinalIgnoreCase))
            {
                p++;
                if (isWord("permission"))
                {
                    p++;
                    return new BoolPredNode(BoolPredKind.HasPerm, left, parseAdd(), null, false);
                }
                if (isWord("weapon"))
                {
                    p++;
                    return new BoolPredNode(BoolPredKind.HasWeapon, left, parseAdd(), null, false);
                }
                return ConstNode.False;
            }

            if (cur.t == TT.Word && cur.s.Equals("can", StringComparison.OrdinalIgnoreCase))
            {
                p++;
                bool neg = false;
                if (isWord("not"))
                {
                    p++;
                    neg = true;
                }
                if (isWord("target"))
                {
                    p++;
                    return new BoolPredNode(BoolPredKind.CanTarget, left, parseAdd(), null, neg);
                }
                return neg ? ConstNode.True : ConstNode.False;
            }

            if (cur.t == TT.Word && cur.s.Equals("starts", StringComparison.OrdinalIgnoreCase) && peek(1).s.Equals("with", StringComparison.OrdinalIgnoreCase))
            {
                p += 2;
                return new BoolPredNode(BoolPredKind.StartsWith, left, parseAdd(), null, false);
            }

            if (cur.t == TT.Word && cur.s.Equals("ends", StringComparison.OrdinalIgnoreCase) && peek(1).s.Equals("with", StringComparison.OrdinalIgnoreCase))
            {
                p += 2;
                return new BoolPredNode(BoolPredKind.EndsWith, left, parseAdd(), null, false);
            }

            if (cur.t == TT.Word && cur.s.Equals("contains", StringComparison.OrdinalIgnoreCase))
            {
                p++;
                return new BoolPredNode(BoolPredKind.Contains, left, parseAdd(), null, false);
            }

            if (cur.t == TT.Op && isCompareOp(cur.s))
            {
                string op = cur.s;
                p++;
                return new CompareOpNode(left, op, parseAdd());
            }
            return left;
        }

        private ExprNode parseAdd()
        {
            var left = parseMul();
            while (cur.t == TT.Op && (cur.s == "+" || cur.s == "-"))
            {
                bool isAdd = cur.s == "+";
                p++;
                left = new AddSubNode(left, isAdd, parseMul());
            }
            return left;
        }

        private ExprNode parseMul()
        {
            var left = parsePow();
            while ((cur.t == TT.Op && (cur.s == "*" || cur.s == "/" || cur.s == "%")) || isWord("mod"))
            {
                string op = isWord("mod") ? "%" : cur.s;
                p++;
                left = new MulDivNode(left, op, parsePow());
            }
            return left;
        }

        private ExprNode parsePow()
        {
            var left = parseUnary();
            while (cur.t == TT.Op && cur.s == "^")
            {
                p++;
                left = new PowNode(left, parseUnary());
            }
            return left;
        }

        private ExprNode parseUnary()
        {
            if (cur.t == TT.Op && cur.s == "-")
            {
                p++;
                var inner = parseUnary();
                if (inner is ConstNode cn && cn.Value is double d)
                    return new ConstNode(-d);
                return new NegNode(inner);
            }
            if (cur.t == TT.Op && cur.s == "+")
            {
                p++;
                return parseUnary();
            }
            return parsePostfix();
        }

        private ExprNode parsePostfix()
        {
            var value = parsePrimary();

            while (true)
            {
                if (cur.t == TT.Poss)
                {
                    p++;
                    var words = new List<string>();
                    while (cur.t == TT.Word && !Breakers.Contains(cur.s))
                    {
                        words.Add(cur.s.ToLower());
                        p++;
                    }
                    value = new PropertyChainNode(value, words.ToArray());
                    continue;
                }
                if (cur.t == TT.Word && cur.s.Equals("as", StringComparison.OrdinalIgnoreCase))
                {
                    int save = p;
                    p++;
                    string phrase = readPhrase();
                    if (phrase == "player pawn")
                    {
                        value = new CastNode(value, CastKind.PlayerPawn);
                        continue;
                    }
                    if (phrase == "player" || phrase == "controller")
                    {
                        value = new CastNode(value, CastKind.Player);
                        continue;
                    }
                    if (phrase == "number")
                    {
                        value = new CastNode(value, CastKind.Number);
                        continue;
                    }
                    if (phrase == "string" || phrase == "text")
                    {
                        value = new CastNode(value, CastKind.String);
                        continue;
                    }
                    p = save;
                    break;
                }
                break;
            }

            return value;
        }

        private ExprNode parsePrimary()
        {
            var tok = cur;
            if (tok.t == TT.Num)
            {
                p++;
                return new ConstNode(tok.n);
            }
            if (tok.t == TT.Str)
            {
                p++;
                return CompileTemplate(plugin, tok.s);
            }
            if (tok.t == TT.Var)
            {
                p++;
                return compileVar(plugin, tok.s);
            }
            if (tok.t == TT.LP)
            {
                p++;
                var v = parseTernary();
                if (cur.t == TT.RP)
                    p++;
                return v;
            }
            if (tok.t != TT.Word)
            {
                p++;
                return ConstNode.Null;
            }

            string wl = tok.s.ToLower();

            switch (wl)
            {
                case "true": p++; return ConstNode.True;
                case "false": p++; return ConstNode.False;
                case "null": p++; return ConstNode.Null;
                case "pi": p++; return new ConstNode(Math.PI);
                case "movetype_fly": p++; return new ConstNode(MoveType_t.MOVETYPE_FLY);
                case "movetype_walk": p++; return new ConstNode(MoveType_t.MOVETYPE_WALK);
                case "movetype_noclip": p++; return new ConstNode(MoveType_t.MOVETYPE_NOCLIP);
                case "movetype_none": p++; return new ConstNode(MoveType_t.MOVETYPE_NONE);
            }

            if (matchPhrase("server", "time")) return new BuiltinNode(BuiltinKind.ServerTime);
            if (matchPhrase("unix", "time")) return new BuiltinNode(BuiltinKind.UnixTime);
            if (matchPhrase("tick", "interval")) return new BuiltinNode(BuiltinKind.TickInterval);
            if (matchPhrase("tick", "count")) return new BuiltinNode(BuiltinKind.TickCount);
            if (matchPhrase("engine", "time")) return new BuiltinNode(BuiltinKind.EngineTime);
            if (matchPhrase("frame", "time")) return new BuiltinNode(BuiltinKind.FrameTime);
            if (matchPhrase("freeze", "period")) return new BuiltinNode(BuiltinKind.FreezePeriod);
            if (matchPhrase("warmup", "period")) return new BuiltinNode(BuiltinKind.WarmupPeriod);
            if (matchPhrase("game", "paused")) return new BuiltinNode(BuiltinKind.GamePaused);
            if (matchPhrase("bomb", "time", "left")) return new BuiltinNode(BuiltinKind.BombTimeLeft);
            if (matchPhrase("bomb", "position")) return new BuiltinNode(BuiltinKind.BombPosition);
            if (matchPhrase("bomb", "planted")) return new BuiltinNode(BuiltinKind.BombPlanted);
            if (matchPhrase("round", "number")) return new BuiltinNode(BuiltinKind.RoundNumber);
            if (matchPhrase("t", "score")) return new BuiltinNode(BuiltinKind.TScore);
            if (matchPhrase("ct", "score")) return new BuiltinNode(BuiltinKind.CtScore);
            if (matchPhrase("player", "count")) return new BuiltinNode(BuiltinKind.PlayerCount);
            if (matchPhrase("alive", "count")) return new BuiltinNode(BuiltinKind.AliveCount);
            if (matchPhrase("terrorist", "count") || matchPhrase("t", "count")) return new BuiltinNode(BuiltinKind.TCount);
            if (matchPhrase("ct", "count") || matchPhrase("counter-terrorist", "count")) return new BuiltinNode(BuiltinKind.CtCount);
            if (matchPhrase("map", "name")) return new BuiltinNode(BuiltinKind.MapName);
            if (matchPhrase("max", "players")) return new BuiltinNode(BuiltinKind.MaxPlayers);
            if (matchPhrase("max", "float")) return new ConstNode((double)float.MaxValue);
            if (matchPhrase("max", "int")) return new ConstNode((double)int.MaxValue);

            if (matchPhrase("entity", "count", "of"))
                return new UnaryOpNode(UnaryOpKind.EntityCountOf, parseUnary());
            if (matchPhrase("entity", "count"))
                return new BuiltinNode(BuiltinKind.EntityCount);

            if (wl == "call")
            {
                p++;
                var fnExpr = parsePrimary();
                var callArgs = new List<ExprNode>();
                if (isWord("with"))
                {
                    p++;
                    callArgs.Add(parseAdd());
                    while (cur.t == TT.Comma)
                    {
                        p++;
                        callArgs.Add(parseAdd());
                    }
                }
                return new CallScriptFuncNode(fnExpr, callArgs.ToArray());
            }

            if (matchPhrase("client", "convar"))
            {
                var cvExpr = parsePrimary();
                if (isWord("of")) p++;
                return new BinaryOpNode(BinaryOpKind.ClientConVar, cvExpr, parseUnary());
            }

            if (wl == "convar")
            {
                p++;
                return new UnaryOpNode(UnaryOpKind.ConVar, parsePrimary());
            }

            if (wl == "cooldown")
            {
                p++;
                var cdName = parsePrimary();
                ExprNode? cdTarget = null;
                if (isWord("of") || isWord("for"))
                {
                    p++;
                    cdTarget = parseUnary();
                }
                return new CooldownNode(cdName, cdTarget);
            }

            if (matchPhrase("player", "named"))
                return new UnaryOpNode(UnaryOpKind.PlayerNamed, parsePrimary());
            if (matchPhrase("player", "with", "userid"))
                return new UnaryOpNode(UnaryOpKind.PlayerUserid, parseUnary());
            if (matchPhrase("player", "with", "slot"))
                return new UnaryOpNode(UnaryOpKind.PlayerSlot, parseUnary());
            if (matchPhrase("player", "with", "steamid"))
                return new UnaryOpNode(UnaryOpKind.PlayerSteamId, parsePrimary());

            if (matchPhrase("random", "element", "of"))
                return new UnaryOpNode(UnaryOpKind.RandomElementOf, parseUnary());
            if (matchPhrase("first", "element", "of"))
                return new UnaryOpNode(UnaryOpKind.FirstElementOf, parseUnary());
            if (matchPhrase("last", "element", "of"))
                return new UnaryOpNode(UnaryOpKind.LastElementOf, parseUnary());

            if (matchPhrase("random", "vector")) return new BuiltinNode(BuiltinKind.RandomVector);
            if (matchPhrase("random", "alive", "terrorist")) return new RandomPlayerNode(2, true);
            if (matchPhrase("random", "alive", "counter-terrorist") || matchPhrase("random", "alive", "ct")) return new RandomPlayerNode(3, true);
            if (matchPhrase("random", "alive", "player")) return new RandomPlayerNode(-1, true);
            if (matchPhrase("random", "terrorist")) return new RandomPlayerNode(2, false);
            if (matchPhrase("random", "counter-terrorist") || matchPhrase("random", "ct")) return new RandomPlayerNode(3, false);
            if (matchPhrase("random", "player")) return new RandomPlayerNode(-1, false);

            if (matchPhrase("nearest", "player", "to"))
                return new UnaryOpNode(UnaryOpKind.NearestPlayer, parseUnary());

            if (matchPhrase("angle", "from"))
            {
                var a = parseAdd();
                if (isWord("to")) p++;
                return new BinaryOpNode(BinaryOpKind.AngleFromTo, a, parseAdd());
            }

            if (wl == "reflect")
            {
                p++;
                var v = parseAdd();
                if (isWord("across")) p++;
                return new BinaryOpNode(BinaryOpKind.Reflect, v, parseAdd());
            }

            if (wl == "slide")
            {
                p++;
                var v = parseAdd();
                if (isWord("along")) p++;
                return new BinaryOpNode(BinaryOpKind.Slide, v, parseAdd());
            }

            if (wl == "schema")
            {
                p++;
                string kind = cur.t == TT.Word ? cur.s.ToLower() : "int";
                if (cur.t == TT.Word) p++;
                if (isWord("of")) p++;
                var ent = parseUnary();
                if (isWord("class")) p++;
                var cls = parsePrimary();
                if (isWord("field")) p++;
                var fld = parsePrimary();
                return new SchemaNode(kind, ent, cls, fld);
            }

            if (matchPhrase("forward", "vector", "of"))
                return new UnaryOpNode(UnaryOpKind.ForwardVec, parseUnary());
            if (matchPhrase("right", "vector", "of"))
                return new UnaryOpNode(UnaryOpKind.RightVec, parseUnary());
            if (matchPhrase("up", "vector", "of"))
                return new UnaryOpNode(UnaryOpKind.UpVec, parseUnary());
            if (matchPhrase("eye", "position", "of"))
                return new UnaryOpNode(UnaryOpKind.EyePos, parseUnary());
            if (matchPhrase("immunity", "of"))
                return new UnaryOpNode(UnaryOpKind.Immunity, parseUnary());

            if (wl == "arg" && peek(1).t == TT.Num)
            {
                int n = (int)peek(1).n;
                p += 2;
                return new ArgNode(n);
            }

            if (matchPhrase("pending", "fake", "kill"))
            {
                if (isWord("exists"))
                {
                    p++;
                    if (isWord("for")) p++;
                    return new UnaryOpNode(UnaryOpKind.PendingExists, parseUnary());
                }
                if (isWord("weapon"))
                {
                    p++;
                    if (isWord("of")) p++;
                    return new UnaryOpNode(UnaryOpKind.PendingWeapon, parseUnary());
                }
                if (isWord("in-air") || isWord("in"))
                {
                    p++;
                    if (isWord("of")) p++;
                    return new UnaryOpNode(UnaryOpKind.PendingInAir, parseUnary());
                }
                return ConstNode.Null;
            }

            if (matchPhrase("random", "number", "between"))
            {
                var a = parseAdd();
                if (isWord("and")) p++;
                return new BinaryOpNode(BinaryOpKind.RandomDouble, a, parseAdd());
            }

            if (matchPhrase("random", "integer", "between") || matchPhrase("random", "int", "between"))
            {
                var a = parseAdd();
                if (isWord("and")) p++;
                return new BinaryOpNode(BinaryOpKind.RandomInt, a, parseAdd());
            }

            if (wl == "uppercase")
            {
                p++;
                return new UnaryOpNode(UnaryOpKind.Uppercase, parseUnary());
            }
            if (wl == "lowercase")
            {
                p++;
                return new UnaryOpNode(UnaryOpKind.Lowercase, parseUnary());
            }
            if (wl == "trim")
            {
                p++;
                return new UnaryOpNode(UnaryOpKind.Trim, parseUnary());
            }

            if (wl == "replace")
            {
                p++;
                var oldExpr = parseAdd();
                if (isWord("with")) p++;
                var newExpr = parseAdd();
                if (isWord("in")) p++;
                var srcExpr = parseAdd();
                return new ReplaceNode(oldExpr, newExpr, srcExpr);
            }

            if (wl == "join")
            {
                p++;
                var lv = parseUnary();
                ExprNode? sep = null;
                if (isWord("with"))
                {
                    p++;
                    sep = parseUnary();
                }
                return new JoinNode(lv, sep);
            }

            if (matchPhrase("substring", "of"))
            {
                var src = parseAdd();
                if (isWord("from")) p++;
                var start = parseAdd();
                ExprNode? end = null;
                if (isWord("to"))
                {
                    p++;
                    end = parseAdd();
                }
                return new SubstringNode(src, start, end);
            }

            if (matchPhrase("index", "of"))
            {
                var needle = parseAdd();
                if (isWord("in")) p++;
                return new BinaryOpNode(BinaryOpKind.IndexOf, needle, parseAdd());
            }

            if (matchPhrase("count", "of") || matchPhrase("size", "of") || matchPhrase("amount", "of"))
                return new UnaryOpNode(UnaryOpKind.SizeOf, parseUnary());

            if (matchPhrase("length", "squared", "of"))
                return new UnaryOpNode(UnaryOpKind.LengthSquaredOf, parseUnary());

            if (matchPhrase("length", "of"))
                return new UnaryOpNode(UnaryOpKind.LengthOf, parseUnary());

            if (matchPhrase("distance", "between"))
            {
                var a = parseAdd();
                if (isWord("and")) p++;
                return new BinaryOpNode(BinaryOpKind.DistanceBetween, a, parseAdd());
            }

            if (matchPhrase("trace", "from"))
            {
                var a = parseAdd();
                if (isWord("to")) p++;
                var b = parseAdd();
                ExprNode? ign = null;
                if (isWord("ignoring") || isWord("ignore"))
                {
                    p++;
                    ign = parseUnary();
                }
                return new TraceNode(a, b, ign);
            }

            if (matchPhrase("normalized", "vector"))
                return new NormalizedVecNode(readArgs());

            if (matchPhrase("weapon", "entity", "from", "handle"))
                return new UnaryOpNode(UnaryOpKind.WeaponFromHandle, parseUnary());

            if (matchPhrase("entity", "from", "handle"))
                return new UnaryOpNode(UnaryOpKind.EntityFromHandle, parseUnary());

            if (matchPhrase("create", "hud", "layout"))
                return new UnaryOpNode(UnaryOpKind.CreateHudLayout, parseUnary());

            if (matchPhrase("create", "entity"))
                return new UnaryOpNode(UnaryOpKind.CreateEntity, parseUnary());

            if (matchPhrase("load", "json"))
                return new UnaryOpNode(UnaryOpKind.LoadJson, parsePrimary());

            if (matchPhrase("gamedata", "signature"))
                return new UnaryOpNode(UnaryOpKind.GamedataSig, parsePrimary());

            if (matchPhrase("gamedata", "offset"))
                return new UnaryOpNode(UnaryOpKind.GamedataOffset, parsePrimary());

            if (matchPhrase("new", "map"))
                return new MathFuncNode("map", Array.Empty<ExprNode>());

            if (matchPhrase("new", "list"))
                return new MathFuncNode("list", Array.Empty<ExprNode>());

            if (wl == "repeat")
            {
                p++;
                var strVal = parsePrimary();
                var count = parseAdd();
                if (isWord("times")) p++;
                return new BinaryOpNode(BinaryOpKind.Repeat, strVal, count);
            }

            if (wl == "entity" && peek(1).t == TT.Num)
            {
                int n = (int)peek(1).n;
                p += 2;
                return new BindNode($"entity {n}");
            }

            if (peek(1).t == TT.LP && isFunction(wl))
            {
                p++;
                return new MathFuncNode(wl, readArgs());
            }

            string? color = ColorCode(wl);
            if (color != null)
            {
                p++;
                return new ConstNode(color);
            }

            var registry = tryRegistry();
            if (registry != null)
                return registry;

            var words = new List<string>();
            while (cur.t == TT.Word && !Breakers.Contains(cur.s))
            {
                words.Add(cur.s);
                p++;
            }
            string phrase = string.Join(" ", words);
            string phraseLower = phrase.ToLower();

            if (isWord("of"))
            {
                p++;
                var target = parseUnary();
                var lowerWords = new string[words.Count];
                for (int k = 0; k < words.Count; k++)
                    lowerWords[k] = words[k].ToLower();
                return new PropertyChainNode(target, lowerWords);
            }

            return new PhraseNode(phrase, phraseLower == "player" || phraseLower == "me");
        }

        private ExprNode? tryRegistry()
        {
            if (cur.t != TT.Word)
                return null;

            var collected = new List<string>();
            int k = 0;
            while (peek(k).t == TT.Word && !Breakers.Contains(peek(k).s))
            {
                collected.Add(peek(k).s);
                k++;
            }

            for (int len = collected.Count; len >= 1; len--)
            {
                string phrase = string.Join(" ", collected.GetRange(0, len));
                string name = Singularize(phrase);
                if (!plugin.isRegistry(name))
                    continue;

                p += len;
                if (cur.t == TT.Word && cur.s.Equals("with", StringComparison.OrdinalIgnoreCase)
                    && peek(1).t == TT.Word && peek(1).s.Equals("handle", StringComparison.OrdinalIgnoreCase))
                {
                    p += 2;
                    return new RegistryNode(name, parseUnary());
                }
                return new RegistryNode(name, null);
            }

            return null;
        }

        private ExprNode[] readArgs()
        {
            var args = new List<ExprNode>();
            if (cur.t == TT.LP)
            {
                p++;
                if (cur.t != TT.RP)
                {
                    args.Add(parseTernary());
                    while (cur.t == TT.Comma)
                    {
                        p++;
                        args.Add(parseTernary());
                    }
                }
                if (cur.t == TT.RP) p++;
            }
            return args.ToArray();
        }

        private static bool isFunction(string name)
        {
            switch (name)
            {
                case "number": case "floor": case "ceil": case "abs": case "round": case "sqrt":
                case "min": case "max": case "sin": case "cos": case "tan":
                case "asin": case "acos": case "atan2": case "log": case "exp":
                case "sign": case "deg": case "rad": case "lerp":
                case "pow": case "clamp": case "dot": case "cross": case "vector": case "angle":
                case "map": case "list": case "get": case "text": case "schema_offset": case "read_mem":
                    return true;
                default: return false;
            }
        }

        private bool matchPhrase(params string[] words)
        {
            for (int k = 0; k < words.Length; k++)
            {
                var t = peek(k);
                if (t.t != TT.Word || !t.s.Equals(words[k], StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            p += words.Length;
            return true;
        }

        private string readPhrase()
        {
            var words = new List<string>();
            while (cur.t == TT.Word && !Breakers.Contains(cur.s))
            {
                words.Add(cur.s);
                p++;
            }
            return string.Join(" ", words).ToLower();
        }

        private static bool isCompareOp(string s) => s == ">" || s == "<" || s == ">=" || s == "<=" || s == "==" || s == "=" || s == "!=" || s == "<>";

        private bool tryParseSubjectPred(bool neg, bool chained, out SubjectPred pred)
        {
            pred = default;

            if (isWord("holding"))
            {
                p++;
                pred = new SubjectPred { Neg = neg, Kind = BoolPredKind.Holding, StrArg = readPhrase() };
                return true;
            }

            if (isWord("in"))
            {
                if (peek(1).t == TT.Word && peek(1).s.Equals("group", StringComparison.OrdinalIgnoreCase))
                {
                    p += 2;
                    pred = new SubjectPred { Neg = neg, Kind = BoolPredKind.InGroup, Right = parseAdd() };
                    return true;
                }
                if (peek(1).t == TT.Word && peek(1).s.Equals("air", StringComparison.OrdinalIgnoreCase))
                {
                    p += 2;
                    pred = new SubjectPred { Neg = neg, Kind = BoolPredKind.InAir };
                    return true;
                }
                if (peek(1).t == TT.Word && peek(1).s.Equals("buyzone", StringComparison.OrdinalIgnoreCase))
                {
                    p += 2;
                    pred = new SubjectPred { Neg = neg, Kind = BoolPredKind.InBuyzone };
                    return true;
                }
            }

            if (isWord("on") && peek(1).t == TT.Word && peek(1).s.Equals("ground", StringComparison.OrdinalIgnoreCase))
            {
                p += 2;
                pred = new SubjectPred { Neg = neg, Kind = BoolPredKind.OnGround };
                return true;
            }

            if (cur.t == TT.Word && (chained ? isChainStateWord(cur.s) : isStateWord(cur.s)))
            {
                string state = cur.s.ToLower();
                p++;
                pred = new SubjectPred { Neg = neg, Kind = BoolPredKind.State, StrArg = state };
                return true;
            }

            if (isWord("a") || isWord("an"))
            {
                p++;
                string state = cur.t == TT.Word ? cur.s.ToLower() : "";
                if (cur.t == TT.Word) p++;
                pred = new SubjectPred { Neg = neg, Kind = BoolPredKind.State, StrArg = state };
                return true;
            }

            return false;
        }

        private static bool isStateWord(string w)
        {
            string l = w.ToLower();
            return l == "valid" || l == "set" || l == "null" || l == "true" || l == "false"
                || l == "dead" || l == "alive" || l == "connected" || l == "empty" || l == "bot"
                || l == "human" || l == "frozen" || l == "scoped" || l == "ducking"
                || l == "muted" || l == "gagged" || l == "active" || l == "ready"
                || l == "glowing" || l == "hidden";
        }

        private static bool isChainStateWord(string w)
        {
            string l = w.ToLower();
            return l == "valid" || l == "set" || l == "null"
                || l == "dead" || l == "alive" || l == "connected" || l == "empty" || l == "bot"
                || l == "human" || l == "frozen" || l == "scoped" || l == "ducking"
                || l == "muted" || l == "gagged" || l == "active" || l == "ready"
                || l == "glowing" || l == "hidden";
        }
    }
}
