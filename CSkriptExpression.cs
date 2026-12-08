using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace CSkript;

public partial class CSkript
{
    private sealed class Expr
    {
        private enum TT { Num, Str, Var, Word, Op, LP, RP, Comma, Poss, End }
        private struct Tok { public TT t; public string s; public double n; }

        private readonly CSkript plugin;
        private readonly ScriptContext ctx;
        private readonly List<Tok> toks = new();
        private int p;

        public Expr(CSkript plugin, ScriptContext ctx, string text)
        {
            this.plugin = plugin;
            this.ctx = ctx;
            lex(text);
        }

        private void lex(string s)
        {
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }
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
                        if (s[j] == '{') depth++;
                        else if (s[j] == '}') { depth--; if (depth == 0) break; }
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
                if (c == '(') { toks.Add(new Tok { t = TT.LP, s = "" }); i++; continue; }
                if (c == ')') { toks.Add(new Tok { t = TT.RP, s = "" }); i++; continue; }
                if (c == ',') { toks.Add(new Tok { t = TT.Comma, s = "" }); i++; continue; }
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
                        if (char.IsLetterOrDigit(d) || d == '_') { sb.Append(d); j++; }
                        else if (d == '-' && j + 1 < s.Length && char.IsLetterOrDigit(s[j + 1])) { sb.Append(d); j++; }
                        else break;
                    }
                    toks.Add(new Tok { t = TT.Word, s = sb.ToString() });
                    i = j;
                    continue;
                }
                if (i + 1 < s.Length && (s.Substring(i, 2) == ">=" || s.Substring(i, 2) == "<=" || s.Substring(i, 2) == "==" || s.Substring(i, 2) == "!=" || s.Substring(i, 2) == "<>"))
                {
                    toks.Add(new Tok { t = TT.Op, s = s.Substring(i, 2) });
                    i += 2;
                    continue;
                }
                if ("<>=+-*/%^".IndexOf(c) >= 0) { toks.Add(new Tok { t = TT.Op, s = c.ToString() }); i++; continue; }
                i++;
            }
        }

        private Tok cur => p < toks.Count ? toks[p] : new Tok { t = TT.End, s = "" };
        private Tok peek(int n) => p + n < toks.Count ? toks[p + n] : new Tok { t = TT.End, s = "" };
        private bool isWord(string w) => cur.t == TT.Word && cur.s.Equals(w, StringComparison.OrdinalIgnoreCase);

        private static readonly HashSet<string> Breakers = new(StringComparer.OrdinalIgnoreCase)
        { "is", "are", "not", "and", "or", "to", "with", "from", "of", "by", "mod", "if", "else", "times", "exists", "contains", "does", "have", "permission", "as", "between" };

        public object? Run() => toks.Count == 0 ? null : parseTernary();

        private object? parseTernary()
        {
            var value = parseOr();
            if (isWord("if"))
            {
                p++;
                var cond = parseOr();
                object? elseVal = null;
                if (isWord("else")) { p++; elseVal = parseOr(); }
                return Bool(cond) ? value : elseVal;
            }
            return value;
        }

        private object? parseOr()
        {
            var left = parseAnd();
            while (isWord("or")) { p++; var right = parseAnd(); left = Bool(left) || Bool(right); }
            return left;
        }

        private object? parseAnd()
        {
            var left = parseNot();
            while (isWord("and")) { p++; var right = parseNot(); left = Bool(left) && Bool(right); }
            return left;
        }

        private object? parseNot()
        {
            if (isWord("not")) { p++; return !Bool(parseNot()); }
            return parseCompare();
        }

        private object? parseCompare()
        {
            var left = parseAdd();

            if (cur.t == TT.Word && cur.s.Equals("exists", StringComparison.OrdinalIgnoreCase))
            {
                p++;
                return left is ListView lv ? lv.Count > 0 : left is RegistryCollection rc ? rc.Count > 0 : left != null;
            }

            if (cur.t == TT.Word && (cur.s.Equals("is", StringComparison.OrdinalIgnoreCase) || cur.s.Equals("are", StringComparison.OrdinalIgnoreCase)))
            {
                p++;
                bool neg = false;
                if (isWord("not")) { p++; neg = true; }

                if (isWord("holding"))
                {
                    p++;
                    string button = readPhrase();
                    bool r = plugin.playerHolding(left, button);
                    return neg ? !r : r;
                }

                if (cur.t == TT.Word && isStateWord(cur.s))
                {
                    string state = cur.s.ToLower();
                    p++;
                    bool r = stateCheck(left, state);
                    return neg ? !r : r;
                }

                if (isWord("a") || isWord("an"))
                {
                    p++;
                    string state = cur.t == TT.Word ? cur.s.ToLower() : "";
                    if (cur.t == TT.Word) p++;
                    bool r = stateCheck(left, state);
                    return neg ? !r : r;
                }

                var right = parseAdd();
                bool eq = equal(left, right);
                return neg ? !eq : eq;
            }

            if (cur.t == TT.Word && cur.s.Equals("does", StringComparison.OrdinalIgnoreCase))
            {
                p++;
                bool neg = false;
                if (isWord("not")) { p++; neg = true; }
                if (isWord("contain") || isWord("contains"))
                {
                    p++;
                    var right = parseAdd();
                    bool r = contains(left, right);
                    return neg ? !r : r;
                }
                if (isWord("have"))
                {
                    p++;
                    if (isWord("permission")) p++;
                    var right = parseAdd();
                    bool r = plugin.playerHasPerm(left, Str(right));
                    return neg ? !r : r;
                }
                return neg;
            }

            if (cur.t == TT.Word && cur.s.Equals("contains", StringComparison.OrdinalIgnoreCase))
            {
                p++;
                var right = parseAdd();
                return contains(left, right);
            }

            if (cur.t == TT.Op && isCompareOp(cur.s)) { string op = cur.s; p++; var right = parseAdd(); return compare(left, op, right); }
            return left;
        }

        private object? parseAdd()
        {
            var left = parseMul();
            while (cur.t == TT.Op && (cur.s == "+" || cur.s == "-"))
            {
                string op = cur.s;
                p++;
                var right = parseMul();
                left = op == "+" ? addValues(left, right) : subValues(left, right);
            }
            return left;
        }

        private object? parseMul()
        {
            var left = parsePow();
            while ((cur.t == TT.Op && (cur.s == "*" || cur.s == "/" || cur.s == "%")) || isWord("mod"))
            {
                string op = isWord("mod") ? "%" : cur.s;
                p++;
                var right = parsePow();
                left = mulValues(left, op, right);
            }
            return left;
        }

        private object? parsePow()
        {
            var left = parseUnary();
            while (cur.t == TT.Op && cur.s == "^")
            {
                p++;
                var right = parseUnary();
                left = Math.Pow(Num(left), Num(right));
            }
            return left;
        }

        private object? parseUnary()
        {
            if (cur.t == TT.Op && cur.s == "-") { p++; return -Num(parseUnary()); }
            if (cur.t == TT.Op && cur.s == "+") { p++; return parseUnary(); }
            return parsePostfix();
        }

        private object? parsePostfix()
        {
            var value = parsePrimary();

            while (true)
            {
                if (cur.t == TT.Poss)
                {
                    p++;
                    var words = new List<string>();
                    while (cur.t == TT.Word && !Breakers.Contains(cur.s)) { words.Add(cur.s.ToLower()); p++; }
                    value = plugin.getPropertyChain(value, words);
                    continue;
                }
                if (cur.t == TT.Word && cur.s.Equals("as", StringComparison.OrdinalIgnoreCase))
                {
                    int save = p;
                    p++;
                    string phrase = readPhrase();
                    if (phrase == "player pawn")
                    {
                        value = value is CBaseEntity e ? e.As<CCSPlayerPawn>() : null;
                        continue;
                    }
                    p = save;
                    break;
                }
                break;
            }

            return value;
        }

        private object? parsePrimary()
        {
            var tok = cur;
            if (tok.t == TT.Num) { p++; return tok.n; }
            if (tok.t == TT.Str) { p++; return plugin.expand(tok.s, ctx); }
            if (tok.t == TT.Var) { p++; return plugin.getVar(plugin.expand(tok.s, ctx), ctx); }
            if (tok.t == TT.LP) { p++; var v = parseTernary(); if (cur.t == TT.RP) p++; return v; }
            if (tok.t != TT.Word) { p++; return null; }

            string wl = tok.s.ToLower();

            if (wl == "true") { p++; return true; }
            if (wl == "false") { p++; return false; }
            if (wl == "null") { p++; return null; }
            if (wl == "pi") { p++; return Math.PI; }
            if (wl == "movetype_fly") { p++; return MoveType_t.MOVETYPE_FLY; }
            if (wl == "movetype_walk") { p++; return MoveType_t.MOVETYPE_WALK; }
            if (wl == "movetype_noclip") { p++; return MoveType_t.MOVETYPE_NOCLIP; }
            if (wl == "movetype_none") { p++; return MoveType_t.MOVETYPE_NONE; }

            if (wl == "server" && peek(1).s.Equals("time", StringComparison.OrdinalIgnoreCase)) { p += 2; return plugin.serverTime(); }
            if (wl == "tick" && peek(1).s.Equals("interval", StringComparison.OrdinalIgnoreCase)) { p += 2; return plugin.tickInterval(); }
            if (wl == "freeze" && peek(1).s.Equals("period", StringComparison.OrdinalIgnoreCase)) { p += 2; return plugin.gameBool("freeze"); }
            if (wl == "warmup" && peek(1).s.Equals("period", StringComparison.OrdinalIgnoreCase)) { p += 2; return plugin.gameBool("warmup"); }
            if (wl == "game" && peek(1).s.Equals("paused", StringComparison.OrdinalIgnoreCase)) { p += 2; return plugin.gameBool("paused"); }
            if (wl == "player" && peek(1).s.Equals("count", StringComparison.OrdinalIgnoreCase)) { p += 2; return (double)plugin.playerCount(); }
            if (wl == "map" && peek(1).s.Equals("name", StringComparison.OrdinalIgnoreCase)) { p += 2; return plugin.mapName(); }
            if (wl == "max" && peek(1).s.Equals("players", StringComparison.OrdinalIgnoreCase)) { p += 2; return (double)plugin.maxPlayers(); }
            if (wl == "max" && peek(1).s.Equals("float", StringComparison.OrdinalIgnoreCase)) { p += 2; return (double)float.MaxValue; }
            if (wl == "max" && peek(1).s.Equals("int", StringComparison.OrdinalIgnoreCase)) { p += 2; return (double)int.MaxValue; }

            if (wl == "arg" && peek(1).t == TT.Num)
            {
                int n = (int)peek(1).n;
                p += 2;
                return ctx.Command?.GetArg(n) ?? "";
            }

            if (matchPhrase("pending", "fake", "kill"))
            {
                if (isWord("exists")) { p++; if (isWord("for")) p++; return plugin.pendingExists(ToInt(parseUnary())); }
                if (isWord("weapon")) { p++; if (isWord("of")) p++; return plugin.pendingWeapon(ToInt(parseUnary())); }
                if (isWord("in-air") || isWord("in")) { p++; if (isWord("of")) p++; return plugin.pendingInAir(ToInt(parseUnary())); }
                return null;
            }

            if (matchPhrase("random", "number", "between"))
            {
                var a = parseAdd();
                if (isWord("and")) p++;
                var b = parseAdd();
                return plugin.randomDouble(Num(a), Num(b));
            }

            if (matchPhrase("random", "integer", "between") || matchPhrase("random", "int", "between"))
            {
                var a = parseAdd();
                if (isWord("and")) p++;
                var b = parseAdd();
                return plugin.randomInt(Num(a), Num(b));
            }

            if (wl == "uppercase") { p++; return Str(parseUnary()).ToUpper(); }
            if (wl == "lowercase") { p++; return Str(parseUnary()).ToLower(); }

            if (matchPhrase("count", "of") || matchPhrase("size", "of") || matchPhrase("amount", "of"))
            {
                var operand = parseUnary();
                return (double)SizeOfVal(operand);
            }

            if (matchPhrase("length", "squared", "of"))
            {
                var v = parseUnary();
                return (double)toVec3(v).LengthSquared();
            }

            if (matchPhrase("length", "of"))
            {
                var v = parseUnary();
                if (v is Vector3 vec) return (double)vec.Length();
                return (double)SizeOfVal(v is string ? v : Str(v));
            }

            if (matchPhrase("distance", "between"))
            {
                var a = parseAdd();
                if (isWord("and")) p++;
                var b = parseAdd();
                return (double)Vector3.Distance(toVec3(a), toVec3(b));
            }

            if (matchPhrase("trace", "from"))
            {
                var a = parseAdd();
                if (isWord("to")) p++;
                var b = parseAdd();
                return plugin.rayTrace(toVec3(a), toVec3(b));
            }

            if (matchPhrase("normalized", "vector"))
            {
                var args = readArgs();
                return Vector3.Normalize(new Vector3((float)Num(args.ElementAtOrDefault(0)), (float)Num(args.ElementAtOrDefault(1)), (float)Num(args.ElementAtOrDefault(2))));
            }

            if (matchPhrase("weapon", "entity", "from", "handle"))
            {
                var handle = ToHandle(parseUnary());
                return handle != nint.Zero ? new CBasePlayerWeapon(handle) : null;
            }

            if (matchPhrase("entity", "from", "handle"))
            {
                var handle = ToHandle(parseUnary());
                return handle != nint.Zero ? new CBaseEntity(handle) : null;
            }

            if (wl == "repeat")
            {
                p++;
                var strVal = parsePrimary();
                var count = parseAdd();
                if (isWord("times")) p++;
                return new string((Str(strVal).Length > 0 ? Str(strVal)[0] : ' '), Math.Max(0, (int)Num(count)));
            }

            if (wl == "entity" && peek(1).t == TT.Num)
            {
                int n = (int)peek(1).n;
                p += 2;
                return ctx.Binds.TryGetValue($"entity {n}", out var ent) ? ent : null;
            }

            if (peek(1).t == TT.LP && isFunction(wl))
                return callFunc(wl);

            string? color = ColorCode(wl);
            if (color != null) { p++; return color; }

            var registry = tryRegistry();
            if (registry.matched)
                return registry.value;

            var words = new List<string>();
            while (cur.t == TT.Word && !Breakers.Contains(cur.s)) { words.Add(cur.s); p++; }
            string phrase = string.Join(" ", words);
            string phraseLower = phrase.ToLower();

            if (ctx.Binds.TryGetValue(phrase, out var bind))
                return bind;

            if (phraseLower == "player" || phraseLower == "me")
                return ctx.Player;

            if (isWord("of")) { p++; var target = parseUnary(); return plugin.getPropertyChain(target, words.Select(x => x.ToLower()).ToList()); }

            return phrase;
        }

        private (bool matched, object? value) tryRegistry()
        {
            if (cur.t != TT.Word)
                return (false, null);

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
                    return (true, plugin.registryGet(name, ToHandle(parseUnary())));
                }
                return (true, plugin.registryAll(name));
            }

            return (false, null);
        }

        private List<object?> readArgs()
        {
            var args = new List<object?>();
            if (cur.t == TT.LP)
            {
                p++;
                if (cur.t != TT.RP)
                {
                    args.Add(parseTernary());
                    while (cur.t == TT.Comma) { p++; args.Add(parseTernary()); }
                }
                if (cur.t == TT.RP) p++;
            }
            return args;
        }

        private object? callFunc(string name)
        {
            p++;
            var args = readArgs();
            double a = args.Count > 0 ? Num(args[0]) : 0;
            double b = args.Count > 1 ? Num(args[1]) : 0;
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
                case "pow": return Math.Pow(a, b);
                case "clamp": return Math.Clamp(a, b, args.Count > 2 ? Num(args[2]) : a);
                case "dot": return (double)Vector3.Dot(toVec3(args.ElementAtOrDefault(0)), toVec3(args.ElementAtOrDefault(1)));
                case "vector": return new Vector3((float)a, (float)b, (float)(args.Count > 2 ? Num(args[2]) : 0));
                case "angle": return new Ang((float)a, (float)b, (float)(args.Count > 2 ? Num(args[2]) : 0));
                default: return null;
            }
        }

        private static bool isFunction(string name)
        {
            switch (name)
            {
                case "number": case "floor": case "ceil": case "abs": case "round": case "sqrt":
                case "min": case "max": case "sin": case "cos": case "tan":
                case "pow": case "clamp": case "dot": case "vector": case "angle": return true;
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
            while (cur.t == TT.Word && !Breakers.Contains(cur.s)) { words.Add(cur.s); p++; }
            return string.Join(" ", words).ToLower();
        }

        private static Vector3 toVec3(object? v)
        {
            if (v is Vector3 vec) return vec;
            return Vector3.Zero;
        }

        private static object? addValues(object? a, object? b)
        {
            if (a is Vector3 va && b is Vector3 vb) return va + vb;
            if (isNumeric(a) && isNumeric(b)) return Num(a) + Num(b);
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
                if (a is Vector3 va && b is Vector3) return va;
                if (a is Vector3 v1) return v1 * (float)Num(b);
                if (b is Vector3 v2) return v2 * (float)Num(a);
                return Num(a) * Num(b);
            }
            double x = Num(a), y = Num(b);
            if (op == "/") return y != 0 ? x / y : 0;
            return y != 0 ? x % y : 0;
        }

        private static bool isCompareOp(string s) => s == ">" || s == "<" || s == ">=" || s == "<=" || s == "==" || s == "=" || s == "!=" || s == "<>";

        private static bool isStateWord(string w)
        {
            string l = w.ToLower();
            return l == "valid" || l == "set" || l == "null" || l == "true" || l == "false" || l == "dead" || l == "alive" || l == "connected" || l == "empty" || l == "bot";
        }

        private bool stateCheck(object? v, string state)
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
                case "empty": return v == null || (v is ListView l && l.Count == 0) || (v is string s && s.Length == 0);
                case "number": case "numeric": return isNumeric(v);
                default: return equal(v, state);
            }
        }

        private static bool isNumeric(object? v)
        {
            if (v is double || v is float || v is int || v is nint) return true;
            return v is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
        }

        private static bool equal(object? a, object? b)
        {
            if (a is CCSPlayerController pa && b is CCSPlayerController pb) return pa.Slot == pb.Slot;
            if (a is nint ha && b is nint hb) return ha == hb;
            if (isNumeric(a) && isNumeric(b)) return Math.Abs(Num(a) - Num(b)) < 1e-9;
            return string.Equals(Str(a), Str(b), StringComparison.OrdinalIgnoreCase);
        }

        private static object compare(object? a, string op, object? b)
        {
            if (op == "==" || op == "=") return equal(a, b);
            if (op == "!=" || op == "<>") return !equal(a, b);
            double x = Num(a), y = Num(b);
            if (op == ">") return x > y;
            if (op == "<") return x < y;
            if (op == ">=") return x >= y;
            if (op == "<=") return x <= y;
            return false;
        }

        private static bool contains(object? a, object? b)
        {
            if (a is ListView lv) return lv.Entries().Any(e => equal(e.value, b));
            return Str(a).Contains(Str(b), StringComparison.OrdinalIgnoreCase);
        }
    }
}
