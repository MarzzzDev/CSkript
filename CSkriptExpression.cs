using CounterStrikeSharp.API;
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
        private struct Tok
        {
            public TT t;
            public string s;
            public double n;
        }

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
                if (i + 1 < s.Length && (s.Substring(i, 2) == ">=" || s.Substring(i, 2) == "<=" || s.Substring(i, 2) == "==" || s.Substring(i, 2) == "!=" || s.Substring(i, 2) == "<>"))
                {
                    toks.Add(new Tok { t = TT.Op, s = s.Substring(i, 2) });
                    i += 2;
                    continue;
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

        private static readonly HashSet<string> Breakers = new(StringComparer.OrdinalIgnoreCase)
        {
            "is", "are", "not", "and", "or", "to", "with", "from", "of", "by", "mod",
            "if", "else", "times", "exists", "contains", "does", "have", "has", "permission",
            "as", "between", "in", "can", "starts", "ends", "across", "along", "class", "field"
        };

        public object? Run() => toks.Count == 0 ? null : parseTernary();

        private object? parseTernary()
        {
            var value = parseOr();
            if (isWord("if"))
            {
                p++;
                var cond = parseOr();
                object? elseVal = null;
                if (isWord("else"))
                {
                    p++;
                    elseVal = parseOr();
                }
                return Bool(cond) ? value : elseVal;
            }
            return value;
        }

        private object? parseOr()
        {
            var left = parseAnd();
            while (isWord("or"))
            {
                p++;
                var right = parseAnd();
                left = Bool(left) || Bool(right);
            }
            return left;
        }

        private object? parseAnd()
        {
            var left = parseNot();
            while (isWord("and"))
            {
                p++;
                var right = parseNot();
                left = Bool(left) && Bool(right);
            }
            return left;
        }

        private object? parseNot()
        {
            if (isWord("not"))
            {
                p++;
                return !Bool(parseNot());
            }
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
                if (isWord("not"))
                {
                    p++;
                    neg = true;
                }

                if (isWord("holding"))
                {
                    p++;
                    string button = readPhrase();
                    bool r = plugin.playerHolding(left, button);
                    return neg ? !r : r;
                }

                if (isWord("in"))
                {
                    p++;
                    if (isWord("group"))
                    {
                        p++;
                        var grp = parseAdd();
                        bool r = plugin.playerInGroup(left, Str(grp));
                        return neg ? !r : r;
                    }
                    if (isWord("air"))
                    {
                        p++;
                        bool r = !plugin.playerOnGround(left);
                        return neg ? !r : r;
                    }
                    if (isWord("buyzone"))
                    {
                        p++;
                        bool r = plugin.playerInBuyzone(left);
                        return neg ? !r : r;
                    }
                }

                if (isWord("on") && peek(1).t == TT.Word && peek(1).s.Equals("ground", StringComparison.OrdinalIgnoreCase))
                {
                    p += 2;
                    bool r = plugin.playerOnGround(left);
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
                if (isWord("not"))
                {
                    p++;
                    neg = true;
                }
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
                    if (isWord("permission"))
                    {
                        p++;
                        var right = parseAdd();
                        bool r = plugin.playerHasPerm(left, Str(right));
                        return neg ? !r : r;
                    }
                    if (isWord("weapon"))
                    {
                        p++;
                        var right = parseAdd();
                        bool r = plugin.playerHasWeapon(left, Str(right));
                        return neg ? !r : r;
                    }
                    var permVal = parseAdd();
                    bool rp = plugin.playerHasPerm(left, Str(permVal));
                    return neg ? !rp : rp;
                }
                if (isWord("start") && peek(1).t == TT.Word && peek(1).s.Equals("with", StringComparison.OrdinalIgnoreCase))
                {
                    p += 2;
                    var right = parseAdd();
                    bool r = Str(left).StartsWith(Str(right), StringComparison.OrdinalIgnoreCase);
                    return neg ? !r : r;
                }
                if (isWord("end") && peek(1).t == TT.Word && peek(1).s.Equals("with", StringComparison.OrdinalIgnoreCase))
                {
                    p += 2;
                    var right = parseAdd();
                    bool r = Str(left).EndsWith(Str(right), StringComparison.OrdinalIgnoreCase);
                    return neg ? !r : r;
                }
                return neg;
            }

            if (cur.t == TT.Word && cur.s.Equals("has", StringComparison.OrdinalIgnoreCase))
            {
                p++;
                if (isWord("permission"))
                {
                    p++;
                    var right = parseAdd();
                    return plugin.playerHasPerm(left, Str(right));
                }
                if (isWord("weapon"))
                {
                    p++;
                    var right = parseAdd();
                    return plugin.playerHasWeapon(left, Str(right));
                }
                return false;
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
                    var right = parseAdd();
                    bool r = plugin.playerCanTarget(left, right);
                    return neg ? !r : r;
                }
                return neg;
            }

            if (cur.t == TT.Word && cur.s.Equals("starts", StringComparison.OrdinalIgnoreCase) && peek(1).s.Equals("with", StringComparison.OrdinalIgnoreCase))
            {
                p += 2;
                var right = parseAdd();
                return Str(left).StartsWith(Str(right), StringComparison.OrdinalIgnoreCase);
            }

            if (cur.t == TT.Word && cur.s.Equals("ends", StringComparison.OrdinalIgnoreCase) && peek(1).s.Equals("with", StringComparison.OrdinalIgnoreCase))
            {
                p += 2;
                var right = parseAdd();
                return Str(left).EndsWith(Str(right), StringComparison.OrdinalIgnoreCase);
            }

            if (cur.t == TT.Word && cur.s.Equals("contains", StringComparison.OrdinalIgnoreCase))
            {
                p++;
                var right = parseAdd();
                return contains(left, right);
            }

            if (cur.t == TT.Op && isCompareOp(cur.s))
            {
                string op = cur.s;
                p++;
                var right = parseAdd();
                return compare(left, op, right);
            }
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
            if (cur.t == TT.Op && cur.s == "-")
            {
                p++;
                return -Num(parseUnary());
            }
            if (cur.t == TT.Op && cur.s == "+")
            {
                p++;
                return parseUnary();
            }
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
                    while (cur.t == TT.Word && !Breakers.Contains(cur.s))
                    {
                        words.Add(cur.s.ToLower());
                        p++;
                    }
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
                    if (phrase == "player" || phrase == "controller")
                    {
                        value = plugin.toController(value);
                        continue;
                    }
                    if (phrase == "number")
                    {
                        value = Num(value);
                        continue;
                    }
                    if (phrase == "string" || phrase == "text")
                    {
                        value = Str(value);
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
            if (tok.t == TT.Num)
            {
                p++;
                return tok.n;
            }
            if (tok.t == TT.Str)
            {
                p++;
                return plugin.expand(tok.s, ctx);
            }
            if (tok.t == TT.Var)
            {
                p++;
                return plugin.getVar(plugin.expand(tok.s, ctx), ctx);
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
                return null;
            }

            string wl = tok.s.ToLower();

            switch (wl)
            {
                case "true": p++; return true;
                case "false": p++; return false;
                case "null": p++; return null;
                case "pi": p++; return Math.PI;
                case "movetype_fly": p++; return MoveType_t.MOVETYPE_FLY;
                case "movetype_walk": p++; return MoveType_t.MOVETYPE_WALK;
                case "movetype_noclip": p++; return MoveType_t.MOVETYPE_NOCLIP;
                case "movetype_none": p++; return MoveType_t.MOVETYPE_NONE;
            }

            if (matchPhrase("server", "time")) return plugin.serverTime();
            if (matchPhrase("unix", "time")) return plugin.unixTime();
            if (matchPhrase("tick", "interval")) return plugin.tickInterval();
            if (matchPhrase("tick", "count")) return (double)plugin.tickCount();
            if (matchPhrase("engine", "time")) return plugin.engineTime();
            if (matchPhrase("frame", "time")) return plugin.frameTime();
            if (matchPhrase("freeze", "period")) return plugin.gameBool("freeze");
            if (matchPhrase("warmup", "period")) return plugin.gameBool("warmup");
            if (matchPhrase("game", "paused")) return plugin.gameBool("paused");
            if (matchPhrase("bomb", "time", "left")) return plugin.bombTimeLeft();
            if (matchPhrase("bomb", "position")) return plugin.bombPosition();
            if (matchPhrase("bomb", "planted")) return plugin.gameBool("bomb");
            if (matchPhrase("round", "number")) return (double)plugin.roundNumber();
            if (matchPhrase("t", "score")) return (double)plugin.teamScore(2);
            if (matchPhrase("ct", "score")) return (double)plugin.teamScore(3);
            if (matchPhrase("player", "count")) return (double)plugin.playerCount();
            if (matchPhrase("alive", "count")) return (double)plugin.aliveCount();
            if (matchPhrase("terrorist", "count") || matchPhrase("t", "count")) return (double)plugin.teamPlayerCount(2);
            if (matchPhrase("ct", "count") || matchPhrase("counter-terrorist", "count")) return (double)plugin.teamPlayerCount(3);
            if (matchPhrase("map", "name")) return plugin.mapName();
            if (matchPhrase("max", "players")) return (double)plugin.maxPlayers();
            if (matchPhrase("max", "float")) return (double)float.MaxValue;
            if (matchPhrase("max", "int")) return (double)int.MaxValue;

            if (matchPhrase("entity", "count", "of"))
                return (double)plugin.entityCount(Str(parseUnary()));
            if (matchPhrase("entity", "count"))
                return (double)plugin.entityCount();

            if (wl == "call")
            {
                p++;
                string fnName = Str(parsePrimary());
                var callArgs = new List<object?>();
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
                return plugin.invokeFunction(fnName, callArgs, ctx);
            }

            if (matchPhrase("client", "convar"))
            {
                string cvName = Str(parsePrimary());
                if (isWord("of")) p++;
                var target = plugin.toController(parseUnary());
                return target != null && target.IsValid ? target.GetConVarValue(cvName) : "";
            }

            if (wl == "convar")
            {
                p++;
                return plugin.getConVarVal(Str(parsePrimary()));
            }

            if (matchPhrase("player", "named"))
                return plugin.findPlayerByName(Str(parsePrimary()));
            if (matchPhrase("player", "with", "userid"))
                return Utilities.GetPlayerFromUserid(ToInt(parseUnary()));
            if (matchPhrase("player", "with", "slot"))
                return Utilities.GetPlayerFromSlot(ToInt(parseUnary()));
            if (matchPhrase("player", "with", "steamid"))
                return plugin.findPlayerBySteamId(Str(parsePrimary()));

            if (matchPhrase("random", "vector")) return plugin.randomUnitVec();
            if (matchPhrase("random", "alive", "terrorist")) return plugin.randomPlayer(2, true);
            if (matchPhrase("random", "alive", "counter-terrorist") || matchPhrase("random", "alive", "ct")) return plugin.randomPlayer(3, true);
            if (matchPhrase("random", "alive", "player")) return plugin.randomPlayer(-1, true);
            if (matchPhrase("random", "terrorist")) return plugin.randomPlayer(2, false);
            if (matchPhrase("random", "counter-terrorist") || matchPhrase("random", "ct")) return plugin.randomPlayer(3, false);
            if (matchPhrase("random", "player")) return plugin.randomPlayer(-1, false);

            if (matchPhrase("nearest", "player", "to"))
                return plugin.nearestPlayerTo(parseUnary());

            if (matchPhrase("angle", "from"))
            {
                var a = parseAdd();
                if (isWord("to")) p++;
                var b = parseAdd();
                return plugin.angleFromTo(ToVec(a), ToVec(b));
            }

            if (wl == "reflect")
            {
                p++;
                Vector3 v = ToVec(parseAdd());
                if (isWord("across")) p++;
                Vector3 n = ToVec(parseAdd());
                if (n.LengthSquared() > 1e-8f) n = Vector3.Normalize(n);
                return v - (2f * Vector3.Dot(v, n) * n);
            }

            if (wl == "slide")
            {
                p++;
                Vector3 v = ToVec(parseAdd());
                if (isWord("along")) p++;
                Vector3 n = ToVec(parseAdd());
                if (n.LengthSquared() > 1e-8f) n = Vector3.Normalize(n);
                return v - (Vector3.Dot(v, n) * n);
            }

            if (wl == "schema")
            {
                p++;
                string kind = cur.t == TT.Word ? cur.s.ToLower() : "int";
                if (cur.t == TT.Word) p++;
                if (isWord("of")) p++;
                var ent = parseUnary();
                if (isWord("class")) p++;
                string cls = Str(parsePrimary());
                if (isWord("field")) p++;
                string fld = Str(parsePrimary());
                return plugin.getSchemaField(ent, kind, cls, fld);
            }

            if (matchPhrase("forward", "vector", "of"))
                return plugin.forwardVectorOf(parseUnary());
            if (matchPhrase("right", "vector", "of"))
                return plugin.rightVectorOf(parseUnary());
            if (matchPhrase("up", "vector", "of"))
                return plugin.upVectorOf(parseUnary());
            if (matchPhrase("eye", "position", "of"))
                return plugin.eyePosOf(parseUnary());
            if (matchPhrase("immunity", "of"))
                return plugin.playerImmunity(parseUnary());

            if (wl == "arg" && peek(1).t == TT.Num)
            {
                int n = (int)peek(1).n;
                p += 2;
                if (ctx.Binds.TryGetValue($"arg {n}", out var farg))
                    return farg;
                return ctx.Command?.GetArg(n) ?? "";
            }

            if (matchPhrase("pending", "fake", "kill"))
            {
                if (isWord("exists"))
                {
                    p++;
                    if (isWord("for")) p++;
                    return plugin.pendingExists(ToInt(parseUnary()));
                }
                if (isWord("weapon"))
                {
                    p++;
                    if (isWord("of")) p++;
                    return plugin.pendingWeapon(ToInt(parseUnary()));
                }
                if (isWord("in-air") || isWord("in"))
                {
                    p++;
                    if (isWord("of")) p++;
                    return plugin.pendingInAir(ToInt(parseUnary()));
                }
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

            if (wl == "uppercase")
            {
                p++;
                return Str(parseUnary()).ToUpper();
            }
            if (wl == "lowercase")
            {
                p++;
                return Str(parseUnary()).ToLower();
            }
            if (wl == "trim")
            {
                p++;
                return Str(parseUnary()).Trim();
            }

            if (wl == "replace")
            {
                p++;
                string oldVal = Str(parseAdd());
                if (isWord("with")) p++;
                string newVal = Str(parseAdd());
                if (isWord("in")) p++;
                string src = Str(parseAdd());
                return oldVal.Length > 0 ? src.Replace(oldVal, newVal, StringComparison.OrdinalIgnoreCase) : src;
            }

            if (wl == "join")
            {
                p++;
                var lv = parseUnary();
                string sep = ", ";
                if (isWord("with"))
                {
                    p++;
                    sep = Str(parseUnary());
                }
                if (lv is ListView list)
                    return string.Join(sep, list.Entries().Select(e => Str(e.value)));
                return Str(lv);
            }

            if (matchPhrase("substring", "of"))
            {
                string src = Str(parseAdd());
                if (isWord("from")) p++;
                int start = Math.Max(0, ToInt(parseAdd()));
                if (isWord("to"))
                {
                    p++;
                    int end = Math.Clamp(ToInt(parseAdd()), start, src.Length);
                    return start < src.Length ? src.Substring(start, end - start) : "";
                }
                return start < src.Length ? src.Substring(start) : "";
            }

            if (matchPhrase("index", "of"))
            {
                string needle = Str(parseAdd());
                if (isWord("in")) p++;
                string hay = Str(parseAdd());
                return (double)hay.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            }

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
                return (double)Vector3.Distance(ToVec(a), ToVec(b));
            }

            if (matchPhrase("trace", "from"))
            {
                var a = parseAdd();
                if (isWord("to")) p++;
                var b = parseAdd();
                return plugin.rayTrace(ToVec(a), ToVec(b));
            }

            if (matchPhrase("normalized", "vector"))
            {
                var args = readArgs();
                var raw = new Vector3((float)Num(args.ElementAtOrDefault(0)), (float)Num(args.ElementAtOrDefault(1)), (float)Num(args.ElementAtOrDefault(2)));
                return raw.LengthSquared() > 1e-8f ? Vector3.Normalize(raw) : Vector3.Zero;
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
            if (color != null)
            {
                p++;
                return color;
            }

            var registry = tryRegistry();
            if (registry.matched)
                return registry.value;

            var words = new List<string>();
            while (cur.t == TT.Word && !Breakers.Contains(cur.s))
            {
                words.Add(cur.s);
                p++;
            }
            string phrase = string.Join(" ", words);
            string phraseLower = phrase.ToLower();

            if (ctx.Binds.TryGetValue(phrase, out var bind))
                return bind;

            if (phraseLower == "player" || phraseLower == "me")
                return ctx.Player;

            if (isWord("of"))
            {
                p++;
                var target = parseUnary();
                return plugin.getPropertyChain(target, words.Select(x => x.ToLower()).ToList());
            }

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
                    while (cur.t == TT.Comma)
                    {
                        p++;
                        args.Add(parseTernary());
                    }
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
            double c = args.Count > 2 ? Num(args[2]) : 0;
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
                case "clamp": return Math.Clamp(a, b, args.Count > 2 ? c : a);
                case "lerp":
                    if (args.Count >= 3 && args[0] is Vector3 va && args[1] is Vector3 vb)
                        return Vector3.Lerp(va, vb, (float)c);
                    return a + (b - a) * c;
                case "dot": return (double)Vector3.Dot(toVec3(args.ElementAtOrDefault(0)), toVec3(args.ElementAtOrDefault(1)));
                case "cross": return Vector3.Cross(toVec3(args.ElementAtOrDefault(0)), toVec3(args.ElementAtOrDefault(1)));
                case "vector": return new Vector3((float)a, (float)b, (float)c);
                case "angle": return new Ang((float)a, (float)b, (float)c);
                default: return null;
            }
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
                if (a is Vector3 va && b is Vector3 vb) return va * vb;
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
            return l == "valid" || l == "set" || l == "null" || l == "true" || l == "false"
                || l == "dead" || l == "alive" || l == "connected" || l == "empty" || l == "bot"
                || l == "human" || l == "frozen" || l == "scoped" || l == "ducking"
                || l == "muted" || l == "gagged";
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
                case "human": return plugin.playerHuman(v);
                case "frozen": return plugin.playerFrozen(v);
                case "scoped": return plugin.playerScoped(v);
                case "ducking": return plugin.playerDucking(v);
                case "muted": return plugin.playerMuted(v);
                case "gagged": return plugin.playerGagged(v);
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
