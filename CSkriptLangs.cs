using System.Text;
using System.Text.RegularExpressions;

namespace CSkript;

public static class LangFrontend
{
    public static readonly string[] Extensions = [".cskript", ".java", ".kt", ".lua", ".py"];

    private static readonly Dictionary<string, string> EventClassMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PlayerDeathEvent"] = "player_death",
        ["PlayerHurtEvent"] = "player_hurt",
        ["PlayerSpawnEvent"] = "player_spawn",
        ["PlayerConnectEvent"] = "player_connect_full",
        ["PlayerDisconnectEvent"] = "player_disconnect",
        ["PlayerChatEvent"] = "chat",
        ["PlayerJumpEvent"] = "player_jump",
        ["PlayerBlindEvent"] = "player_blind",
        ["PlayerTeamEvent"] = "player_team",
        ["WeaponFireEvent"] = "weapon_fire",
        ["WeaponReloadEvent"] = "weapon_reload",
        ["WeaponZoomEvent"] = "weapon_zoom",
        ["RoundStartEvent"] = "round_start",
        ["RoundEndEvent"] = "round_end",
        ["RoundFreezeEndEvent"] = "round_freeze_end",
        ["RoundPrestartEvent"] = "round_prestart",
        ["BombPlantedEvent"] = "bomb_planted",
        ["BombDefusedEvent"] = "bomb_defused",
        ["BombExplodedEvent"] = "bomb_exploded",
        ["BombDroppedEvent"] = "bomb_dropped",
        ["BombPickupEvent"] = "bomb_pickup",
        ["ItemPickupEvent"] = "item_pickup",
        ["FlashbangDetonateEvent"] = "flashbang_detonate",
        ["HegrenadeDetonateEvent"] = "hegrenade_detonate",
        ["SmokegrenadeDetonateEvent"] = "smokegrenade_detonate",
        ["PlayerDeath"] = "player_death",
        ["PlayerHurt"] = "player_hurt",
        ["PlayerSpawn"] = "player_spawn",
        ["PlayerConnect"] = "player_connect_full",
        ["PlayerDisconnect"] = "player_disconnect",
        ["PlayerChat"] = "chat",
        ["WeaponFire"] = "weapon_fire",
        ["RoundStart"] = "round_start",
        ["RoundEnd"] = "round_end",
        ["BombPlanted"] = "bomb_planted",
        ["BombDefused"] = "bomb_defused",
        ["BombExploded"] = "bomb_exploded",
    };

    public static string Preprocess(string filePath, string text)
    {
        string ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext == ".disabled")
            ext = Path.GetExtension(filePath[..^".disabled".Length]).ToLowerInvariant();

        return ext switch
        {
            ".java" => transpileJava(text),
            ".kt" => transpileKotlin(text),
            ".lua" => transpileLua(text),
            ".py" => transpilePython(text),
            _ => text,
        };
    }

    private static string stripQuotes(string s)
    {
        s = s.Trim();
        if (s.Length >= 2 && ((s[0] == '"' && s[^1] == '"') || (s[0] == '\'' && s[^1] == '\'')))
            return s[1..^1];
        return s;
    }

    private static string mapEventName(string raw)
    {
        string s = raw.Trim().Trim('"', '\'');
        if (EventClassMap.TryGetValue(s, out var mapped))
            return mapped;
        if (s.EndsWith("Event", StringComparison.Ordinal) && s.Length > 5)
            s = s[..^5];
        if (!s.Contains('_') && s.Any(char.IsUpper))
            s = Regex.Replace(s, "(?<!^)([A-Z])", "_$1").ToLowerInvariant();
        return s.ToLowerInvariant();
    }

    private static string stripLineComment(string line, string token)
    {
        bool inStr = false;
        char quote = '\0';
        for (int i = 0; i <= line.Length - token.Length; i++)
        {
            char c = line[i];
            if (inStr)
            {
                if (c == '\\') { i++; continue; }
                if (c == quote) inStr = false;
                continue;
            }
            if (c == '"' || c == '\'') { inStr = true; quote = c; continue; }
            if (line.AsSpan(i).StartsWith(token))
                return line[..i].TrimEnd();
        }
        return line;
    }

    private static string stripBlockComments(string src, string open, string close)
    {
        var sb = new StringBuilder(src.Length);
        int i = 0;
        bool inStr = false;
        char q = '\0';
        while (i < src.Length)
        {
            char c = src[i];
            if (inStr)
            {
                sb.Append(c);
                if (c == '\\' && i + 1 < src.Length) { sb.Append(src[i + 1]); i += 2; continue; }
                if (c == q) inStr = false;
                i++;
                continue;
            }
            if (c == '"' || c == '\'') { inStr = true; q = c; sb.Append(c); i++; continue; }
            if (i + open.Length <= src.Length && src.AsSpan(i, open.Length).SequenceEqual(open))
            {
                int end = src.IndexOf(close, i + open.Length, StringComparison.Ordinal);
                if (end < 0) break;
                foreach (char k in src.AsSpan(i, end + close.Length - i))
                    if (k == '\n') sb.Append('\n');
                i = end + close.Length;
                continue;
            }
            sb.Append(c);
            i++;
        }
        return sb.ToString();
    }

    private static List<string> splitArgs(string s)
    {
        var res = new List<string>();
        int depth = 0, start = 0;
        bool inStr = false;
        char q = '\0';
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (inStr)
            {
                if (c == '\\') { i++; continue; }
                if (c == q) inStr = false;
                continue;
            }
            if (c == '"' || c == '\'') { inStr = true; q = c; }
            else if (c == '(' || c == '[' || c == '{') depth++;
            else if (c == ')' || c == ']' || c == '}') depth--;
            else if (c == ',' && depth == 0)
            {
                res.Add(s[start..i].Trim());
                start = i + 1;
            }
        }
        string tail = s[start..].Trim();
        if (tail.Length > 0) res.Add(tail);
        return res;
    }

    private static List<string> splitTopLevel(string s, string op)
    {
        var res = new List<string>();
        int depth = 0, start = 0;
        bool inStr = false;
        char q = '\0';
        for (int i = 0; i <= s.Length - op.Length; i++)
        {
            char c = s[i];
            if (inStr)
            {
                if (c == '\\') { i++; continue; }
                if (c == q) inStr = false;
                continue;
            }
            if (c == '"' || c == '\'') { inStr = true; q = c; continue; }
            if (c == '(' || c == '[' || c == '{') { depth++; continue; }
            if (c == ')' || c == ']' || c == '}') { depth--; continue; }
            if (depth == 0 && s.AsSpan(i, op.Length).SequenceEqual(op))
            {
                res.Add(s[start..i].Trim());
                start = i + op.Length;
                i += op.Length - 1;
            }
        }
        res.Add(s[start..].Trim());
        return res;
    }

    private static int findOutsideStrings(string s, char target)
    {
        bool inStr = false;
        char q = '\0';
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (inStr)
            {
                if (c == '\\') { i++; continue; }
                if (c == q) inStr = false;
                continue;
            }
            if (c == '"' || c == '\'') { inStr = true; q = c; }
            else if (c == target) return i;
        }
        return -1;
    }

    private static string pad(int level) => new(' ', level * 4);

    private static string translateSessionKey(string k, HashSet<string> locals, string eventVar, string lang)
    {
        return Regex.Replace(k, @"\$\{([^}]+)\}|\{([^}]+)\}", m =>
        {
            string inner = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            return "%" + translateAtom(inner.Trim(), locals, eventVar, lang) + "%";
        });
    }

    private static string translateExpr(string expr, HashSet<string> locals, string eventVar, string lang)
    {
        expr = expr.Trim();
        if (expr.Length == 0) return expr;

        var mPyTern = Regex.Match(expr, @"^(.+?)\s+if\s+(.+?)\s+else\s+(.+)$");
        if (lang == "py" && mPyTern.Success)
        {
            string a = translateExpr(mPyTern.Groups[1].Value, locals, eventVar, lang);
            string c = translateCond(mPyTern.Groups[2].Value, locals, eventVar, lang);
            string b = translateExpr(mPyTern.Groups[3].Value, locals, eventVar, lang);
            return $"{a} if {c} else {b}";
        }

        var mKtIf = Regex.Match(expr, @"^if\s*\((.+?)\)\s+(.+?)\s+else\s+(.+)$");
        if (lang == "kt" && mKtIf.Success)
        {
            string c = translateCond(mKtIf.Groups[1].Value, locals, eventVar, lang);
            string a = translateExpr(mKtIf.Groups[2].Value, locals, eventVar, lang);
            string b = translateExpr(mKtIf.Groups[3].Value, locals, eventVar, lang);
            return $"{a} if {c} else {b}";
        }

        if (lang == "java")
        {
            var qParts = splitTopLevel(expr, "?");
            if (qParts.Count == 2)
            {
                var cParts = splitTopLevel(qParts[1], ":");
                if (cParts.Count == 2)
                {
                    string c = translateCond(qParts[0], locals, eventVar, lang);
                    string a = translateExpr(cParts[0], locals, eventVar, lang);
                    string b = translateExpr(cParts[1], locals, eventVar, lang);
                    return $"{a} if {c} else {b}";
                }
            }
        }

        if ((expr.StartsWith("f\"") && expr.EndsWith("\"")) || (expr.StartsWith("f'") && expr.EndsWith("'")))
            return translateFString(expr[2..^1], locals, eventVar, lang);

        if (lang == "kt" && expr.StartsWith('"') && expr.EndsWith('"') && expr.Contains('$'))
            return translateKotlinString(expr[1..^1], locals, eventVar);

        string concatOp = lang == "lua" ? ".." : "+";
        var parts = splitTopLevel(expr, concatOp);
        if (parts.Count > 1 && parts.Any(p => p.StartsWith('"') || p.StartsWith('\'') || p.StartsWith("f\"") || p.StartsWith("f'")))
        {
            var sb = new StringBuilder("\"");
            foreach (var p in parts)
            {
                string t = p.Trim();
                if ((t.StartsWith('"') && t.EndsWith('"')) || (t.StartsWith('\'') && t.EndsWith('\'')))
                    sb.Append(t[1..^1]);
                else if ((t.StartsWith("f\"") && t.EndsWith("\"")) || (t.StartsWith("f'") && t.EndsWith("'")))
                    sb.Append(translateFString(t[2..^1], locals, eventVar, lang)[1..^1]);
                else if (lang == "kt" && t.StartsWith('"') && t.EndsWith('"') && t.Contains('$'))
                    sb.Append(translateKotlinString(t[1..^1], locals, eventVar)[1..^1]);
                else
                    sb.Append('%').Append(translateAtom(t, locals, eventVar, lang)).Append('%');
            }
            sb.Append('"');
            return sb.ToString();
        }

        return translateAtom(expr, locals, eventVar, lang);
    }

    private static string translateFString(string inner, HashSet<string> locals, string eventVar, string lang)
    {
        string replaced = Regex.Replace(inner, @"\{([^{}]+)\}", m =>
            "%" + translateAtom(m.Groups[1].Value.Trim(), locals, eventVar, lang) + "%");
        return "\"" + replaced + "\"";
    }

    private static string translateKotlinString(string inner, HashSet<string> locals, string eventVar)
    {
        string step1 = Regex.Replace(inner, @"\$\{([^}]+)\}", m =>
            "%" + translateAtom(m.Groups[1].Value.Trim(), locals, eventVar, "kt") + "%");
        string step2 = Regex.Replace(step1, @"\$([A-Za-z_][A-Za-z0-9_]*)", m =>
            "%" + translateAtom(m.Groups[1].Value, locals, eventVar, "kt") + "%");
        return "\"" + step2 + "\"";
    }

    private static string translateAtom(string s, HashSet<string> locals, string eventVar, string lang)
    {
        s = s.Trim();
        if (s.Length == 0) return s;
        if (s.StartsWith('\'') && s.EndsWith('\'') && s.Length >= 2)
            return "\"" + s[1..^1] + "\"";
        if (s.StartsWith('"') && s.EndsWith('"'))
            return s;

        var mStore = Regex.Match(s, @"^(?:Store|store)\.get\(\s*[""']([^""']+)[""']\s*\)$|^store\[\s*[""']([^""']+)[""']\s*\]$");
        if (mStore.Success)
            return "{" + translateSessionKey(mStore.Groups[1].Success ? mStore.Groups[1].Value : mStore.Groups[2].Value, locals, eventVar, lang) + "}";

        var mSess = Regex.Match(s, @"^(?:Session|session)\.get\(\s*[""']([^""']+)[""']\s*\)$|^session\[\s*[""']([^""']+)[""']\s*\]$");
        if (mSess.Success)
            return "{-" + translateSessionKey(mSess.Groups[1].Success ? mSess.Groups[1].Value : mSess.Groups[2].Value, locals, eventVar, lang) + "}";

        var mNum = Regex.Match(s, @"^(?:Integer\.parseInt|Double\.parseDouble|Float\.parseFloat|int|float|tonumber)\((.+)\)$");
        if (mNum.Success)
            return $"number({translateExpr(mNum.Groups[1].Value, locals, eventVar, lang)})";

        var mToNum = Regex.Match(s, @"^(.+?)\.(?:toInt|toDouble|toFloat)\(\)$");
        if (mToNum.Success)
            return $"number({translateExpr(mToNum.Groups[1].Value, locals, eventVar, lang)})";

        var mStr = Regex.Match(s, @"^(?:String\.valueOf|str|tostring)\((.+)\)$");
        if (mStr.Success)
            return $"text({translateExpr(mStr.Groups[1].Value, locals, eventVar, lang)})";

        var mFind = Regex.Match(s, @"^(?:Server\.getPlayer|player\.Find|find_player|playerNamed|getPlayer)\((.+)\)$");
        if (mFind.Success)
            return "player named " + translateExpr(mFind.Groups[1].Value, locals, eventVar, lang);

        var mCvarGet = Regex.Match(s, @"^(?:Server\.getConvar|get_convar|getConvar)\((.+)\)$");
        if (mCvarGet.Success)
            return "convar " + translateExpr(mCvarGet.Groups[1].Value, locals, eventVar, lang);

        var mMath2 = Regex.Match(s, @"^(?:Math\.|math\.)?(min|max|random)\((.+)\)$");
        if (mMath2.Success)
        {
            string fn = mMath2.Groups[1].Value.ToLowerInvariant();
            var a = splitArgs(mMath2.Groups[2].Value);
            if (a.Count == 2)
                return $"{fn}({translateExpr(a[0], locals, eventVar, lang)}, {translateExpr(a[1], locals, eventVar, lang)})";
        }

        var mMath1 = Regex.Match(s, @"^(?:Math\.|math\.)?(floor|ceil|round|abs|sqrt)\((.+)\)$");
        if (mMath1.Success)
            return $"{mMath1.Groups[1].Value.ToLowerInvariant()}({translateExpr(mMath1.Groups[2].Value, locals, eventVar, lang)})";

        var mArg = Regex.Match(s, @"^args\[(\d+)\]$");
        if (mArg.Success)
        {
            int idx = int.Parse(mArg.Groups[1].Value);
            return lang == "lua" ? $"arg {idx}" : $"arg {idx + 1}";
        }
        if (s is "args.length" or "args.size" or "#args" or "len(args)")
            return "arg-count";
        if (s is "argString" or "arg_string" or "args.joinToString(\" \")" or "\" \".join(args)")
            return "arg-string";

        if (s is "Server.mapName()" or "map_name()" or "mapName") return "map name";
        if (s is "Server.playerCount()" or "player_count()" or "playerCount") return "player count";
        if (s is "Server.aliveCount()" or "alive_count()" or "aliveCount") return "alive count";

        if (!string.IsNullOrEmpty(eventVar))
        {
            var mEv = Regex.Match(s, @"^" + Regex.Escape(eventVar) + @"(?:\.|:)(\w+)(?:\(\))?$");
            if (mEv.Success)
            {
                string prop = mEv.Groups[1].Value.ToLowerInvariant();
                return prop switch
                {
                    "getattacker" or "attacker" => "attacker",
                    "getvictim" or "victim" => "victim",
                    "getplayer" or "player" or "getsender" or "sender" => "player",
                    "getdamage" or "damage" => "damage",
                    "getweapon" or "weapon" => "weapon",
                    "isheadshot" or "headshot" => "headshot",
                    "getmessage" or "message" => "message",
                    _ => prop,
                };
            }
        }

        var mMember = Regex.Match(s, @"^([A-Za-z_][A-Za-z0-9_]*)(?:\.|:)(\w+)(?:\((.*)\))?$");
        if (mMember.Success)
        {
            string obj = mMember.Groups[1].Value;
            string mem = mMember.Groups[2].Value;
            string argStr = mMember.Groups[3].Value.Trim();
            string target = resolveRef(obj, locals);
            string ml = mem.ToLowerInvariant();

            if (ml is "haspermission" or "has_permission" && argStr.Length > 0)
                return $"{target} has permission {translateExpr(argStr, locals, eventVar, lang)}";
            if (ml is "isvalid" or "is_valid") return $"{target} is valid";
            if (ml is "isalive" or "is_alive") return $"{target} is alive";
            if (ml is "isdead" or "is_dead") return $"{target} is not alive";
            if (ml is "isbot" or "is_bot") return $"{target} is a bot";
            if (ml is "isct" or "is_ct") return $"{target}'s team = \"ct\"";
            if (ml is "ist" or "is_t") return $"{target}'s team = \"t\"";

            string? skProp = ml switch
            {
                "getname" or "name" => "name",
                "gethealth" or "health" or "hp" => "health",
                "getarmor" or "armor" => "armor",
                "getsteamid" or "steamid" or "steam_id" => "steamid",
                "getteam" or "team" => "team",
                "getmoney" or "money" => "money",
                "getposition" or "getlocation" or "position" or "pos" => "position",
                "geteyeposition" or "eye_position" or "eyePos" => "eye position",
                "getvelocity" or "velocity" => "velocity",
                "getweapon" or "weapon" => "weapon",
                "getspeed" or "speed" => "speed",
                "getgravity" or "gravity" => "gravity",
                _ => null,
            };
            if (skProp != null)
                return $"{target}'s {skProp}";
        }

        if (s is "None" or "nil" or "null") return "none";
        if (s is "True" or "true") return "true";
        if (s is "False" or "false") return "false";

        if (Regex.IsMatch(s, @"^[A-Za-z_][A-Za-z0-9_]*$"))
            return resolveRef(s, locals);

        string outExpr = Regex.Replace(s, @"([A-Za-z_][A-Za-z0-9_]*)(?:\.|:)(\w+)(?:\(\))?", m =>
            translateAtom(m.Value, locals, eventVar, lang));
        foreach (var v in locals.OrderByDescending(x => x.Length))
            outExpr = Regex.Replace(outExpr, @"(?<!\{_)\b" + Regex.Escape(v) + @"\b", "{_" + v + "}");
        return outExpr;
    }

    private static string resolveRef(string name, HashSet<string> locals)
    {
        if (locals.Contains(name))
            return "{_" + name + "}";
        string low = name.ToLowerInvariant();
        if (low is "sender" or "player" or "attacker" or "victim" or "damage" or "weapon" or "headshot" or "message")
            return low;
        return "{_" + name + "}";
    }

    private static string translateCond(string cond, HashSet<string> locals, string eventVar, string lang)
    {
        cond = cond.Trim();
        while (cond.StartsWith('(') && cond.EndsWith(')') && isWrappedParens(cond))
            cond = cond[1..^1].Trim();

        var orParts = splitTopLevel(cond, lang is "py" or "lua" ? " or " : "||");
        if (orParts.Count > 1)
            return string.Join(" or ", orParts.Select(p => translateCond(p, locals, eventVar, lang)));

        var andParts = splitTopLevel(cond, lang is "py" or "lua" ? " and " : "&&");
        if (andParts.Count > 1)
            return string.Join(" and ", andParts.Select(p => translateCond(p, locals, eventVar, lang)));

        if (cond.StartsWith('!') && !cond.StartsWith("!="))
            return negateCond(cond[1..].Trim(), locals, eventVar, lang);
        if (cond.StartsWith("not ", StringComparison.OrdinalIgnoreCase))
            return negateCond(cond[4..].Trim(), locals, eventVar, lang);

        foreach (var op in new[] { "==", "!=", "~=", ">=", "<=", ">", "<" })
        {
            var lr = splitTopLevel(cond, op);
            if (lr.Count == 2)
            {
                string l = translateExpr(lr[0], locals, eventVar, lang);
                string r = lr[1].Trim();
                bool rNull = r is "null" or "nil" or "None";
                if (rNull)
                {
                    bool isEq = op == "==";
                    if (l.StartsWith("{"))
                        return isEq ? $"{l} is not set" : $"{l} is set";
                    return isEq ? $"{l} is not valid" : $"{l} is valid";
                }
                string rr = translateExpr(r, locals, eventVar, lang);
                string skOp = op switch { "==" => "=", "~=" => "!=", _ => op };
                return $"{l} {skOp} {rr}";
            }
        }

        string atom = translateAtom(cond, locals, eventVar, lang);
        if (atom.Contains(" has permission ") || atom.Contains(" is valid") || atom.Contains(" is alive") || atom.Contains(" is not alive") || atom.Contains(" is a bot") || atom.Contains(" = "))
            return atom;
        if (atom.StartsWith("{"))
            return $"{atom} is set";
        return $"{atom} is valid";
    }

    private static string negateCond(string inner, HashSet<string> locals, string eventVar, string lang)
    {
        string c = translateCond(inner, locals, eventVar, lang);
        if (c.Contains(" has permission ")) return c.Replace(" has permission ", " does not have permission ");
        if (c.EndsWith(" is valid")) return c[..^" is valid".Length] + " is not valid";
        if (c.EndsWith(" is alive")) return c[..^" is alive".Length] + " is not alive";
        if (c.EndsWith(" is set")) return c[..^" is set".Length] + " is not set";
        return "not " + c;
    }

    private static bool isWrappedParens(string s)
    {
        int d = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '(') d++;
            else if (s[i] == ')') d--;
            if (d == 0 && i < s.Length - 1) return false;
        }
        return d == 0;
    }

    private static string? translateStatement(string stmt, HashSet<string> locals, string eventVar, string lang)
    {
        stmt = stmt.Trim().TrimEnd(';').Trim();
        if (stmt.Length == 0) return null;

        if (stmt is "return" or "stop") return "stop";
        if (stmt is "pass") return null;
        if (stmt is "break" or "continue") return stmt;
        if (stmt.StartsWith("return "))
            return "return " + translateExpr(stmt[7..], locals, eventVar, lang);

        var mRaw = Regex.Match(stmt, @"^(?:CSkript\.run|cskript)\((.+)\)$");
        if (mRaw.Success)
            return stripQuotes(mRaw.Groups[1].Value.Trim()).Replace("\\\"", "\"").Replace("\\'", "'");

        var mLog = Regex.Match(stmt, @"^(?:System\.out\.println|println|print|console\.log)\((.+)\)$");
        if (mLog.Success)
            return "log " + translateExpr(mLog.Groups[1].Value, locals, eventVar, lang);

        var mCancel = Regex.Match(stmt, @"^(?:[A-Za-z_]\w*\.(?:setCancelled|cancel)\((?:true|True)?\)|cancel_event\(\))$");
        if (mCancel.Success)
            return "cancel event";

        var mStoreSet = Regex.Match(stmt, @"^(?:Store|store)\.set\(\s*[""']([^""']+)[""']\s*,\s*(.+)\)$|^store\[\s*[""']([^""']+)[""']\s*\]\s*=\s*(.+)$");
        if (mStoreSet.Success)
        {
            string k = mStoreSet.Groups[1].Success ? mStoreSet.Groups[1].Value : mStoreSet.Groups[3].Value;
            string v = mStoreSet.Groups[2].Success ? mStoreSet.Groups[2].Value : mStoreSet.Groups[4].Value;
            return $"set {{{translateSessionKey(k, locals, eventVar, lang)}}} to {translateExpr(v, locals, eventVar, lang)}";
        }
        var mStoreDel = Regex.Match(stmt, @"^(?:Store|store)\.(?:delete|remove)\(\s*[""']([^""']+)[""']\s*\)$|^del\s+store\[\s*[""']([^""']+)[""']\s*\]$");
        if (mStoreDel.Success)
        {
            string k = mStoreDel.Groups[1].Success ? mStoreDel.Groups[1].Value : mStoreDel.Groups[2].Value;
            return "delete {" + translateSessionKey(k, locals, eventVar, lang) + "}";
        }

        var mSessSet = Regex.Match(stmt, @"^(?:Session|session)\.set\(\s*[""']([^""']+)[""']\s*,\s*(.+)\)$|^session\[\s*[""']([^""']+)[""']\s*\]\s*=\s*(.+)$");
        if (mSessSet.Success)
        {
            string k = mSessSet.Groups[1].Success ? mSessSet.Groups[1].Value : mSessSet.Groups[3].Value;
            string v = mSessSet.Groups[2].Success ? mSessSet.Groups[2].Value : mSessSet.Groups[4].Value;
            return $"set {{-{translateSessionKey(k, locals, eventVar, lang)}}} to {translateExpr(v, locals, eventVar, lang)}";
        }
        var mSessDel = Regex.Match(stmt, @"^(?:Session|session)\.(?:delete|remove)\(\s*[""']([^""']+)[""']\s*\)$|^del\s+session\[\s*[""']([^""']+)[""']\s*\]$");
        if (mSessDel.Success)
        {
            string k = mSessDel.Groups[1].Success ? mSessDel.Groups[1].Value : mSessDel.Groups[2].Value;
            return "delete {-" + translateSessionKey(k, locals, eventVar, lang) + "}";
        }

        var mBroad = Regex.Match(stmt, @"^(?:Server\.broadcast|server\.Broadcast|broadcast)\((.+)\)$");
        if (mBroad.Success)
            return "broadcast " + translateExpr(mBroad.Groups[1].Value, locals, eventVar, lang);

        var mCvar = Regex.Match(stmt, @"^(?:Server\.setConvar|server\.ConVar|set_convar|setConvar)\((.+)\)$");
        if (mCvar.Success)
        {
            var a = splitArgs(mCvar.Groups[1].Value);
            if (a.Count >= 2)
                return $"set convar {translateExpr(a[0], locals, eventVar, lang)} to {translateExpr(a[1], locals, eventVar, lang)}";
        }

        var mExec = Regex.Match(stmt, @"^(?:Server\.execute|server\.Command|server_cmd|executeCommand)\((.+)\)$");
        if (mExec.Success)
            return "execute server command " + translateExpr(mExec.Groups[1].Value, locals, eventVar, lang);

        var mPause = Regex.Match(stmt, @"^(?:Server\.pauseMatch|pause_match|pauseMatch)\(\)$");
        if (mPause.Success) return "pause match";
        var mUnpause = Regex.Match(stmt, @"^(?:Server\.unpauseMatch|unpause_match|unpauseMatch)\(\)$");
        if (mUnpause.Success) return "unpause match";

        var mEnd = Regex.Match(stmt, @"^(?:Server\.terminateRound|terminate_round|terminateRound)\((.*)\)$");
        if (mEnd.Success)
            return $"terminate round in {(mEnd.Groups[1].Value.Trim().Length > 0 ? mEnd.Groups[1].Value.Trim() : "2")} seconds";

        var mPropAssign = Regex.Match(stmt, @"^([A-Za-z_]\w*)\.(\w+)\s*=\s*(.+)$");
        if (mPropAssign.Success)
        {
            string t = resolveRef(mPropAssign.Groups[1].Value, locals);
            string p = mPropAssign.Groups[2].Value.ToLowerInvariant();
            string v = translateExpr(mPropAssign.Groups[3].Value, locals, eventVar, lang);
            return p switch
            {
                "health" or "hp" => $"set health of {t} to {v}",
                "armor" => $"set armor of {t} to {v}",
                "speed" => $"set speed of {t} to {v}",
                "gravity" => $"set gravity of {t} to {v}",
                "money" => $"set money of {t} to {v}",
                "team" => $"set team of {t} to {v}",
                "model" => $"set model of {t} to {v}",
                "scale" => $"set scale of {t} to {v}",
                _ => null,
            };
        }

        var mChained = Regex.Match(stmt, @"^([A-Za-z_]\w*)\.(\w+)(?:\(\))?(?:\.|:)(\w+)\((.*)\)$");
        if (mChained.Success && !string.IsNullOrEmpty(eventVar) && mChained.Groups[1].Value == eventVar)
        {
            string subTarget = translateAtom($"{eventVar}.{mChained.Groups[2].Value}", locals, eventVar, lang);
            return translateStatement($"{subTarget}.{mChained.Groups[3].Value}({mChained.Groups[4].Value})", locals, eventVar, lang);
        }

        var mCall = Regex.Match(stmt, @"^([A-Za-z_]\w*)(?:\.|:)(\w+)\((.*)\)$");
        if (mCall.Success)
        {
            string obj = mCall.Groups[1].Value;
            string meth = mCall.Groups[2].Value.ToLowerInvariant();
            var args = splitArgs(mCall.Groups[3].Value);
            string t = resolveRef(obj, locals);
            string A(int i) => i < args.Count ? translateExpr(args[i], locals, eventVar, lang) : "";

            return meth switch
            {
                "sendmessage" or "send_chat" or "sendchat" or "chatprint" => $"send chat {A(0)} to {t}",
                "sendcenter" or "send_center" or "centerprint" => $"send center {A(0)} to {t}",
                "sendalert" or "send_alert" or "alertprint" => $"send alert {A(0)} to {t}",
                "heal" => $"heal {t}",
                "kill" => $"kill {t}",
                "respawn" => $"respawn {t}",
                "freeze" => $"freeze {t}",
                "unfreeze" => $"unfreeze {t}",
                "noclip" => $"noclip {t}",
                "unnoclip" => $"unnoclip {t}",
                "mute" => $"mute {t}",
                "unmute" => $"unmute {t}",
                "hide" => $"hide {t}",
                "unhide" => $"unhide {t}",
                "unglow" => $"unglow {t}",
                "stripweapons" or "strip_weapons" or "strip" => $"strip weapons of {t}",
                "dropweapon" or "drop_weapon" => $"drop weapon of {t}",
                "refillammo" or "refill_ammo" => $"refill ammo of {t}",
                "sethealth" or "set_health" => $"set health of {t} to {A(0)}",
                "setarmor" or "set_armor" => $"set armor of {t} to {A(0)}",
                "setspeed" or "set_speed" => $"set speed of {t} to {A(0)}",
                "setgravity" or "set_gravity" => $"set gravity of {t} to {A(0)}",
                "setmoney" or "set_money" => $"set money of {t} to {A(0)}",
                "setteam" or "set_team" => $"set team of {t} to {A(0)}",
                "setmodel" or "set_model" => $"set model of {t} to {A(0)}",
                "setscale" or "set_scale" => $"set scale of {t} to {A(0)}",
                "setgod" or "set_god" => args.Count > 0 && args[0].Equals("false", StringComparison.OrdinalIgnoreCase) ? $"ungod {t}" : $"god {t}",
                "giveweapon" or "give_weapon" or "give" => $"give {A(0)} to {t}",
                "teleport" or "tp" => $"teleport {t} to {A(0)}",
                "playsound" or "play_sound" => $"play sound {A(0)} to {t}",
                "damage" => $"damage {t} by {A(0)}",
                "bury" => $"bury {t} by {(args.Count > 0 ? A(0) : "40")}",
                "unbury" => $"unbury {t} by {(args.Count > 0 ? A(0) : "40")}",
                "slap" => $"slap {t} for {(args.Count > 0 ? A(0) : "5")} damage with force {(args.Count > 1 ? A(1) : "450")}",
                "blind" => $"blind {t} for {(args.Count > 0 ? A(0) : "4")} seconds",
                "shake" => $"shake {t} amplitude {(args.Count > 0 ? A(0) : "10")} for {(args.Count > 1 ? A(1) : "1")} seconds",
                "glow" => $"glow {t} color {A(0)} {A(1)} {A(2)}",
                "setcolor" or "set_color" => $"color {t} to {A(0)} {A(1)} {A(2)} {(args.Count > 3 ? A(3) : "255")}",
                "kick" => $"kick {t}",
                "openmenu" or "open_menu" => $"open html menu {A(0)} for {t}",
                _ => null,
            };
        }

        var mInc = Regex.Match(stmt, @"^([A-Za-z_]\w*)\s*(\+\+|--)$");
        if (mInc.Success)
        {
            string v = mInc.Groups[1].Value;
            locals.Add(v);
            return mInc.Groups[2].Value == "++" ? $"add 1 to {{_{v}}}" : $"remove 1 from {{_{v}}}";
        }

        var mComp = Regex.Match(stmt, @"^([A-Za-z_]\w*)\s*(\+=|-=)\s*(.+)$");
        if (mComp.Success)
        {
            string v = mComp.Groups[1].Value;
            locals.Add(v);
            string rhs = translateExpr(mComp.Groups[3].Value, locals, eventVar, lang);
            return mComp.Groups[2].Value == "+=" ? $"add {rhs} to {{_{v}}}" : $"remove {rhs} from {{_{v}}}";
        }

        var mDecl = Regex.Match(stmt, @"^(?:(?:local|val|var|final|int|double|float|long|String|boolean|bool|Player|Entity|const)\s+)*([A-Za-z_]\w*)\s*=\s*(.+)$");
        if (mDecl.Success)
        {
            string v = mDecl.Groups[1].Value;
            locals.Add(v);
            return $"set {{_{v}}} to {translateExpr(mDecl.Groups[2].Value, locals, eventVar, lang)}";
        }

        var mFn = Regex.Match(stmt, @"^([A-Za-z_]\w*)\((.*)\)$");
        if (mFn.Success)
        {
            string fn = mFn.Groups[1].Value;
            var args = splitArgs(mFn.Groups[2].Value);
            if (args.Count == 0) return $"call \"{fn}\"";
            return $"call \"{fn}\" with " + string.Join(", ", args.Select(a => translateExpr(a, locals, eventVar, lang)));
        }

        return stmt;
    }

    private static string buildCommandHeader(string name, List<string> aliases)
    {
        if (aliases.Count == 0) return $"command \"{name}\":";
        return $"command \"{name}\" with aliases " + string.Join(", ", aliases.Select(a => $"\"{a}\"")) + ":";
    }

    private static string transpileJava(string src)
    {
        src = stripBlockComments(src.Replace("\r\n", "\n"), "/*", "*/");
        var lines = src.Split('\n').Select(l => stripLineComment(l, "//").Trim()).Where(l => l.Length > 0).ToList();
        var sb = new StringBuilder();
        var pendingAnnots = new List<string>();
        var consts = new Dictionary<string, string>(StringComparer.Ordinal);

        int i = 0;
        while (i < lines.Count)
        {
            string line = lines[i];
            if (line.StartsWith("package ") || line.StartsWith("import ")) { i++; continue; }
            if (Regex.IsMatch(line, @"^(?:public\s+)?class\s+\w+")) { i++; continue; }
            if (line == "{" || line == "}") { i++; continue; }

            if (line.StartsWith('@'))
            {
                pendingAnnots.Add(line);
                i++;
                continue;
            }

            var mField = Regex.Match(line, @"^(?:private|public|protected)?\s*(?:static\s+)?(?:final\s+)?(?:String|int|double|boolean|float)\s+(\w+)\s*=\s*(.+);$");
            if (mField.Success && pendingAnnots.Count == 0)
            {
                consts[mField.Groups[1].Value] = mField.Groups[2].Value.Trim();
                i++;
                continue;
            }

            var mMethod = Regex.Match(line, @"^(?:public|private|protected)?\s*(?:static\s+)?(\w+)\s+(\w+)\s*\(([^)]*)\)\s*\{?$");
            if (mMethod.Success)
            {
                string methodName = mMethod.Groups[2].Value;
                string paramStr = mMethod.Groups[3].Value.Trim();
                var paramNames = new List<string>();
                if (paramStr.Length > 0)
                {
                    foreach (var p in splitArgs(paramStr))
                    {
                        var toks = p.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                        if (toks.Length >= 2) paramNames.Add(toks[^1]);
                    }
                }

                var bodyLines = collectBraceBlock(lines, ref i);
                var locals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string eventVar = "";
                string? header = null;
                bool isCmd = false;
                bool isFn = false;

                foreach (var a in pendingAnnots)
                {
                    if (a.StartsWith("@EventHandler"))
                    {
                        bool pre = a.Contains("pre = true") || a.Contains("pre=true");
                        string evName = "";
                        var mStr = Regex.Match(a, @"""([^""]+)""");
                        if (mStr.Success) evName = mapEventName(mStr.Groups[1].Value);
                        if (paramStr.Length > 0)
                        {
                            var p0 = splitArgs(paramStr)[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                            if (p0.Length >= 2)
                            {
                                if (evName.Length == 0) evName = mapEventName(p0[0]);
                                eventVar = p0[1];
                            }
                        }
                        if (evName.Length == 0) evName = mapEventName(methodName);
                        header = pre ? $"on pre {evName}:" : $"on {evName}:";
                    }
                    else if (a.StartsWith("@Command"))
                    {
                        isCmd = true;
                        var mName = Regex.Match(a, @"name\s*=\s*""([^""]+)""|@Command\(\s*""([^""]+)""");
                        string cmdName = mName.Success ? (mName.Groups[1].Success ? mName.Groups[1].Value : mName.Groups[2].Value) : methodName.ToLowerInvariant();
                        var aliases = new List<string>();
                        var mAl = Regex.Match(a, @"aliases\s*=\s*\{([^}]*)\}");
                        if (mAl.Success)
                            foreach (Match am in Regex.Matches(mAl.Groups[1].Value, @"""([^""]+)"""))
                                aliases.Add(am.Groups[1].Value);
                        header = buildCommandHeader(cmdName, aliases);
                    }
                    else if (a.StartsWith("@Schedule") || a.StartsWith("@Every"))
                    {
                        var mDur = Regex.Match(a, @"""([^""]+)""");
                        header = $"every {normalizeDuration(mDur.Success ? mDur.Groups[1].Value : "10s")}:";
                    }
                    else if (a.StartsWith("@Tick")) header = "every tick:";
                    else if (a.StartsWith("@OnLoad")) header = "on load:";
                    else if (a.StartsWith("@OnUnload")) header = "on unload:";
                }
                pendingAnnots.Clear();

                if (header == null)
                {
                    isFn = true;
                    header = $"function \"{methodName}\":";
                }

                sb.AppendLine(header);
                foreach (var kv in consts)
                {
                    locals.Add(kv.Key);
                    sb.AppendLine($"{pad(1)}set {{_{kv.Key}}} to {translateExpr(kv.Value, locals, eventVar, "java")}");
                }
                if (isCmd && paramNames.Count > 0 && !paramNames[0].Equals("sender", StringComparison.OrdinalIgnoreCase))
                {
                    locals.Add(paramNames[0]);
                    sb.AppendLine($"{pad(1)}set {{_{paramNames[0]}}} to sender");
                }
                if (isFn)
                {
                    for (int pi = 0; pi < paramNames.Count; pi++)
                    {
                        locals.Add(paramNames[pi]);
                        sb.AppendLine($"{pad(1)}set {{_{paramNames[pi]}}} to arg {pi + 1}");
                    }
                }
                emitBraceBody(sb, bodyLines, 1, locals, eventVar, "java");
                sb.AppendLine();
                continue;
            }
            i++;
        }
        return sb.ToString();
    }

    private static string transpileKotlin(string src)
    {
        src = stripBlockComments(src.Replace("\r\n", "\n"), "/*", "*/");
        var lines = src.Split('\n').Select(l => stripLineComment(l, "//").Trim()).Where(l => l.Length > 0).ToList();
        var sb = new StringBuilder();
        var consts = new Dictionary<string, string>(StringComparer.Ordinal);
        int i = 0;

        while (i < lines.Count)
        {
            string line = lines[i];
            if (line.StartsWith("package ") || line.StartsWith("import ")) { i++; continue; }

            var mConst = Regex.Match(line, @"^(?:const\s+)?(?:val|var)\s+(\w+)\s*=\s*(.+)$");
            if (mConst.Success && !line.EndsWith('{'))
            {
                consts[mConst.Groups[1].Value] = mConst.Groups[2].Value.Trim();
                i++;
                continue;
            }

            var mOnGen = Regex.Match(line, @"^(on|onPre)\s*<\s*(\w+)\s*>\s*(?:\{.*)?$");
            if (mOnGen.Success)
            {
                string ev = mapEventName(mOnGen.Groups[2].Value);
                string hdr = mOnGen.Groups[1].Value == "onPre" ? $"on pre {ev}:" : $"on {ev}:";
                var body = collectBraceBlock(lines, ref i);
                string evVar = extractKotlinLambdaParam(body, "it");
                sb.AppendLine(hdr);
                var locals = emitConsts(sb, consts, "kt");
                emitBraceBody(sb, body, 1, locals, evVar, "kt");
                sb.AppendLine();
                continue;
            }

            var mOnStr = Regex.Match(line, @"^(on|onPre)\(\s*""([^""]+)""\s*\)\s*(?:\{.*)?$");
            if (mOnStr.Success)
            {
                string ev = mapEventName(mOnStr.Groups[2].Value);
                string hdr = mOnStr.Groups[1].Value == "onPre" ? $"on pre {ev}:" : $"on {ev}:";
                var body = collectBraceBlock(lines, ref i);
                string evVar = extractKotlinLambdaParam(body, "it");
                sb.AppendLine(hdr);
                var locals = emitConsts(sb, consts, "kt");
                emitBraceBody(sb, body, 1, locals, evVar, "kt");
                sb.AppendLine();
                continue;
            }

            var mCmd = Regex.Match(line, @"^command\(\s*""([^""]+)""(.*)\)\s*\{?$");
            if (mCmd.Success)
            {
                string name = mCmd.Groups[1].Value;
                var aliases = new List<string>();
                foreach (Match am in Regex.Matches(mCmd.Groups[2].Value, @"""([^""]+)"""))
                    aliases.Add(am.Groups[1].Value);
                var body = collectBraceBlock(lines, ref i);
                sb.AppendLine(buildCommandHeader(name, aliases));
                var locals = emitConsts(sb, consts, "kt");
                emitBraceBody(sb, body, 1, locals, "", "kt");
                sb.AppendLine();
                continue;
            }

            var mEvery = Regex.Match(line, @"^every\(\s*""([^""]+)""\s*\)\s*\{?$");
            if (mEvery.Success)
            {
                var body = collectBraceBlock(lines, ref i);
                sb.AppendLine($"every {normalizeDuration(mEvery.Groups[1].Value)}:");
                var locals = emitConsts(sb, consts, "kt");
                emitBraceBody(sb, body, 1, locals, "", "kt");
                sb.AppendLine();
                continue;
            }

            if (line.StartsWith("onLoad") || line.StartsWith("onUnload") || line.StartsWith("onTick"))
            {
                string hdr = line.StartsWith("onLoad") ? "on load:" : line.StartsWith("onUnload") ? "on unload:" : "every tick:";
                var body = collectBraceBlock(lines, ref i);
                sb.AppendLine(hdr);
                var locals = emitConsts(sb, consts, "kt");
                emitBraceBody(sb, body, 1, locals, "", "kt");
                sb.AppendLine();
                continue;
            }

            var mFun = Regex.Match(line, @"^fun\s+(\w+)\s*\(([^)]*)\)\s*\{?$");
            if (mFun.Success)
            {
                string fnName = mFun.Groups[1].Value;
                string pStr = mFun.Groups[2].Value.Trim();
                var body = collectBraceBlock(lines, ref i);
                sb.AppendLine($"function \"{fnName}\":");
                var locals = emitConsts(sb, consts, "kt");
                if (pStr.Length > 0)
                {
                    var ps = splitArgs(pStr);
                    for (int pi = 0; pi < ps.Count; pi++)
                    {
                        string pname = ps[pi].Split(':')[0].Trim();
                        locals.Add(pname);
                        sb.AppendLine($"{pad(1)}set {{_{pname}}} to arg {pi + 1}");
                    }
                }
                emitBraceBody(sb, body, 1, locals, "", "kt");
                sb.AppendLine();
                continue;
            }

            i++;
        }
        return sb.ToString();
    }

    private static string extractKotlinLambdaParam(List<string> body, string fallback)
    {
        if (body.Count == 0) return fallback;
        var m = Regex.Match(body[0], @"^(\w+)\s*->\s*(.*)$");
        if (!m.Success) return fallback;
        string rest = m.Groups[2].Value.Trim();
        if (rest.Length > 0) body[0] = rest;
        else body.RemoveAt(0);
        return m.Groups[1].Value;
    }

    private static HashSet<string> emitConsts(StringBuilder sb, Dictionary<string, string> consts, string lang)
    {
        var locals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in consts)
        {
            locals.Add(kv.Key);
            sb.AppendLine($"{pad(1)}set {{_{kv.Key}}} to {translateExpr(kv.Value, locals, "", lang)}");
        }
        return locals;
    }

    private static List<string> collectBraceBlock(List<string> lines, ref int i)
    {
        var body = new List<string>();
        int depth = 0;
        bool opened = false;
        while (i < lines.Count)
        {
            string l = lines[i];
            int openCount = countBrace(l, '{');
            int closeCount = countBrace(l, '}');
            if (!opened)
            {
                if (openCount > 0)
                {
                    opened = true;
                    depth += openCount - closeCount;
                    int idx = findOutsideStrings(l, '{');
                    string after = idx >= 0 ? l[(idx + 1)..].Trim() : "";
                    if (depth == 0 && after.EndsWith('}'))
                        after = after[..^1].Trim();
                    if (after.Length > 0) body.Add(after);
                    i++;
                    if (depth <= 0) break;
                    continue;
                }
                i++;
                continue;
            }

            if (depth == 1 && l.TrimStart().StartsWith('}') && openCount > 0)
            {
                lines[i] = l.TrimStart()[1..].TrimStart();
                break;
            }

            depth += openCount - closeCount;
            if (depth <= 0)
            {
                string before = l.TrimEnd();
                before = Regex.Replace(before, @"\}\s*\)?;?$", "").Trim();
                if (before.Length > 0) body.Add(before);
                i++;
                break;
            }
            body.Add(l);
            i++;
        }
        return body;
    }

    private static int countBrace(string s, char target)
    {
        int n = 0;
        bool inStr = false;
        char q = '\0';
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (inStr)
            {
                if (c == '\\') { i++; continue; }
                if (c == q) inStr = false;
                continue;
            }
            if (c == '"' || c == '\'') { inStr = true; q = c; }
            else if (c == target) n++;
        }
        return n;
    }

    private static void emitBraceBody(StringBuilder sb, List<string> lines, int indent, HashSet<string> locals, string eventVar, string lang)
    {
        int i = 0;
        while (i < lines.Count)
        {
            string l = lines[i].Trim();
            if (l.Length == 0 || l == "{" || l == "}") { i++; continue; }

            bool nextIsBrace = i + 1 < lines.Count && lines[i + 1].TrimStart().StartsWith('{');
            var mIf = Regex.Match(l, @"^(else\s+if|if)\s*\((.+)\)\s*\{?$");
            if (mIf.Success && (l.EndsWith('{') || nextIsBrace))
            {
                string kw = mIf.Groups[1].Value.StartsWith("else") ? "else if" : "if";
                string cond = translateCond(mIf.Groups[2].Value, locals, eventVar, lang);
                var sub = collectBraceBlock(lines, ref i);
                sb.AppendLine($"{pad(indent)}{kw} {cond}:");
                emitBraceBody(sb, sub, indent + 1, new HashSet<string>(locals, StringComparer.OrdinalIgnoreCase), eventVar, lang);
                continue;
            }

            if (l.StartsWith("if") && !l.EndsWith('{') && !nextIsBrace)
            {
                int openP = l.IndexOf('(');
                if (openP >= 2 && l[..openP].Trim() == "if")
                {
                    int d = 0, closeP = -1;
                    for (int ci = openP; ci < l.Length; ci++)
                    {
                        if (l[ci] == '(') d++;
                        else if (l[ci] == ')') { d--; if (d == 0) { closeP = ci; break; } }
                    }
                    if (closeP > openP && closeP + 1 < l.Length)
                    {
                        string condStr = l[(openP + 1)..closeP];
                        string actStr = l[(closeP + 1)..].Trim();
                        if (actStr.Length > 0 && !actStr.StartsWith('{'))
                        {
                            string cond = translateCond(condStr, locals, eventVar, lang);
                            string? act = translateStatement(actStr, locals, eventVar, lang);
                            if (!string.IsNullOrEmpty(act))
                                sb.AppendLine($"{pad(indent)}if {cond} then {act}");
                            i++;
                            continue;
                        }
                    }
                }
            }

            if (Regex.IsMatch(l, @"^}?\s*else\s*\{?$"))
            {
                var sub = collectBraceBlock(lines, ref i);
                sb.AppendLine($"{pad(indent)}else:");
                emitBraceBody(sb, sub, indent + 1, new HashSet<string>(locals, StringComparer.OrdinalIgnoreCase), eventVar, lang);
                continue;
            }

            var mWhile = Regex.Match(l, @"^while\s*\((.+)\)\s*\{?$");
            if (mWhile.Success)
            {
                string cond = translateCond(mWhile.Groups[1].Value, locals, eventVar, lang);
                var sub = collectBraceBlock(lines, ref i);
                sb.AppendLine($"{pad(indent)}while {cond}:");
                emitBraceBody(sb, sub, indent + 1, new HashSet<string>(locals, StringComparer.OrdinalIgnoreCase), eventVar, lang);
                continue;
            }

            var mRepeat = Regex.Match(l, @"^repeat\s*\((.+)\)\s*\{?$");
            if (mRepeat.Success)
            {
                string count = translateExpr(mRepeat.Groups[1].Value, locals, eventVar, lang);
                var sub = collectBraceBlock(lines, ref i);
                sb.AppendLine($"{pad(indent)}loop {count} times:");
                emitBraceBody(sb, sub, indent + 1, new HashSet<string>(locals, StringComparer.OrdinalIgnoreCase), eventVar, lang);
                continue;
            }

            var mNumFor = Regex.Match(l, @"^for\s*\(\s*(?:int\s+)?(\w+)\s*=\s*([^;]+);\s*([^;]+);\s*([^)]+)\)\s*\{?$");
            if (mNumFor.Success)
            {
                string v = mNumFor.Groups[1].Value;
                string initVal = translateExpr(mNumFor.Groups[2].Value, locals, eventVar, lang);
                var subLocals = new HashSet<string>(locals, StringComparer.OrdinalIgnoreCase) { v };
                string cond = translateCond(mNumFor.Groups[3].Value, subLocals, eventVar, lang);
                string? stepStmt = translateStatement(mNumFor.Groups[4].Value, subLocals, eventVar, lang);
                var sub = collectBraceBlock(lines, ref i);
                sb.AppendLine($"{pad(indent)}set {{_{v}}} to {initVal}");
                sb.AppendLine($"{pad(indent)}while {cond}:");
                emitBraceBody(sb, sub, indent + 1, subLocals, eventVar, lang);
                if (!string.IsNullOrEmpty(stepStmt))
                    sb.AppendLine($"{pad(indent + 1)}{stepStmt}");
                continue;
            }

            var mKtRange = Regex.Match(l, @"^for\s*\(\s*(\w+)\s+in\s+([^\s.]+)\s*(\.\.|until)\s*([^)]+)\)\s*\{?$");
            if (mKtRange.Success)
            {
                string v = mKtRange.Groups[1].Value;
                string startVal = translateExpr(mKtRange.Groups[2].Value, locals, eventVar, lang);
                string op = mKtRange.Groups[3].Value == ".." ? "<=" : "<";
                string endVal = translateExpr(mKtRange.Groups[4].Value, locals, eventVar, lang);
                var sub = collectBraceBlock(lines, ref i);
                var subLocals = new HashSet<string>(locals, StringComparer.OrdinalIgnoreCase) { v };
                sb.AppendLine($"{pad(indent)}set {{_{v}}} to {startVal}");
                sb.AppendLine($"{pad(indent)}while {{_{v}}} {op} {endVal}:");
                emitBraceBody(sb, sub, indent + 1, subLocals, eventVar, lang);
                sb.AppendLine($"{pad(indent + 1)}add 1 to {{_{v}}}");
                continue;
            }

            var mFor = Regex.Match(l, @"^for\s*\(\s*(?:Player\s+)?(\w+)\s*(?::|in)\s*(.+)\)\s*\{?$");
            if (mFor.Success)
            {
                string v = mFor.Groups[1].Value;
                string col = mFor.Groups[2].Value.Trim().ToLowerInvariant();
                string loopHdr = col.Contains("alive") ? "loop all alive players:"
                    : col.Contains("ct") ? "loop all ct players:"
                    : col.Contains("t") && !col.Contains("get") ? "loop all t players:"
                    : "loop all players:";
                var sub = collectBraceBlock(lines, ref i);
                var subLocals = new HashSet<string>(locals, StringComparer.OrdinalIgnoreCase) { v };
                sb.AppendLine($"{pad(indent)}{loopHdr}");
                sb.AppendLine($"{pad(indent + 1)}set {{_{v}}} to loop-player");
                emitBraceBody(sb, sub, indent + 1, subLocals, eventVar, lang);
                continue;
            }

            var mAfter = Regex.Match(l, @"^(?:Server\.after|after)\(\s*""([^""]+)"".*\{?$");
            if (mAfter.Success)
            {
                var sub = collectBraceBlock(lines, ref i);
                sb.AppendLine($"{pad(indent)}after {normalizeDuration(mAfter.Groups[1].Value)}:");
                emitBraceBody(sb, sub, indent + 1, new HashSet<string>(locals, StringComparer.OrdinalIgnoreCase), eventVar, lang);
                continue;
            }

            string? tr = translateStatement(l, locals, eventVar, lang);
            if (!string.IsNullOrEmpty(tr))
                sb.AppendLine($"{pad(indent)}{tr}");
            i++;
        }
    }

    private static string transpileLua(string src)
    {
        src = stripBlockComments(src.Replace("\r\n", "\n"), "--[[", "]]");
        var lines = src.Split('\n').Select(l => stripLineComment(l, "--").Trim()).Where(l => l.Length > 0).ToList();
        var sb = new StringBuilder();
        var consts = new Dictionary<string, string>(StringComparer.Ordinal);
        int i = 0;

        while (i < lines.Count)
        {
            string line = lines[i];

            var mHook = Regex.Match(line, @"^(?:hook\.Add|on)\(\s*[""']([^""']+)[""']\s*(?:,\s*[""'][^""']+[""']\s*)?,\s*function\s*\(([^)]*)\)$");
            if (mHook.Success)
            {
                string ev = mapEventName(mHook.Groups[1].Value);
                string evVar = mHook.Groups[2].Value.Trim();
                var body = collectLuaBlock(lines, ref i);
                sb.AppendLine($"on {ev}:");
                var locals = emitConsts(sb, consts, "lua");
                emitLuaBody(sb, body, 1, locals, evVar);
                sb.AppendLine();
                continue;
            }

            var mCmd = Regex.Match(line, @"^(?:concommand\.Add|command)\(\s*[""']([^""']+)[""']\s*,\s*function\s*\(([^)]*)\)$");
            if (mCmd.Success)
            {
                var pNames = splitArgs(mCmd.Groups[2].Value);
                var body = collectLuaBlock(lines, ref i);
                sb.AppendLine($"command \"{mCmd.Groups[1].Value}\":");
                var locals = emitConsts(sb, consts, "lua");
                if (pNames.Count > 0 && !pNames[0].Equals("sender", StringComparison.OrdinalIgnoreCase))
                {
                    locals.Add(pNames[0]);
                    sb.AppendLine($"{pad(1)}set {{_{pNames[0]}}} to sender");
                }
                emitLuaBody(sb, body, 1, locals, "");
                sb.AppendLine();
                continue;
            }

            var mEvery = Regex.Match(line, @"^timer\.Every\(\s*[""']([^""']+)[""']\s*,\s*function\s*\(\)$");
            if (mEvery.Success)
            {
                var body = collectLuaBlock(lines, ref i);
                sb.AppendLine($"every {normalizeDuration(mEvery.Groups[1].Value)}:");
                var locals = emitConsts(sb, consts, "lua");
                emitLuaBody(sb, body, 1, locals, "");
                sb.AppendLine();
                continue;
            }

            var mFn = Regex.Match(line, @"^(?:local\s+)?function\s+(\w+)\s*\(([^)]*)\)$");
            if (mFn.Success)
            {
                var pNames = splitArgs(mFn.Groups[2].Value);
                var body = collectLuaBlock(lines, ref i);
                sb.AppendLine($"function \"{mFn.Groups[1].Value}\":");
                var locals = emitConsts(sb, consts, "lua");
                for (int pi = 0; pi < pNames.Count; pi++)
                {
                    locals.Add(pNames[pi]);
                    sb.AppendLine($"{pad(1)}set {{_{pNames[pi]}}} to arg {pi + 1}");
                }
                emitLuaBody(sb, body, 1, locals, "");
                sb.AppendLine();
                continue;
            }

            var mTopVar = Regex.Match(line, @"^(?:local\s+)?([A-Za-z_]\w*)\s*=\s*(.+)$");
            if (mTopVar.Success)
            {
                consts[mTopVar.Groups[1].Value] = mTopVar.Groups[2].Value.Trim();
                i++;
                continue;
            }

            i++;
        }
        return sb.ToString();
    }

    private static List<string> collectLuaBlock(List<string> lines, ref int i)
    {
        var body = new List<string>();
        int depth = 1;
        i++;
        while (i < lines.Count && depth > 0)
        {
            string l = lines[i];
            bool opens = Regex.IsMatch(l, @"\b(function\s*\(|then$|do$)") && !Regex.IsMatch(l, @"\bend\s*\)?$");
            bool closes = Regex.IsMatch(l, @"^end\s*\)?$");
            if (opens) depth++;
            if (closes)
            {
                depth--;
                i++;
                if (depth == 0) break;
                body.Add("end");
                continue;
            }
            body.Add(l);
            i++;
        }
        return body;
    }

    private static void emitLuaBody(StringBuilder sb, List<string> lines, int indent, HashSet<string> locals, string eventVar)
    {
        var closeHooks = new Stack<string?>();
        int i = 0;
        while (i < lines.Count)
        {
            string l = lines[i].Trim();
            if (l.Length == 0) { i++; continue; }

            var mIfInline = Regex.Match(l, @"^if\s+(.+?)\s+then\s+(.+?)\s+end$");
            if (mIfInline.Success)
            {
                string cond = translateCond(mIfInline.Groups[1].Value, locals, eventVar, "lua");
                string? act = translateStatement(mIfInline.Groups[2].Value, locals, eventVar, "lua");
                if (!string.IsNullOrEmpty(act))
                    sb.AppendLine($"{pad(indent)}if {cond} then {act}");
                i++;
                continue;
            }

            var mElseIf = Regex.Match(l, @"^elseif\s+(.+?)\s+then$");
            if (mElseIf.Success)
            {
                indent = Math.Max(1, indent - 1);
                sb.AppendLine($"{pad(indent)}else if {translateCond(mElseIf.Groups[1].Value, locals, eventVar, "lua")}:");
                indent++;
                i++;
                continue;
            }

            var mIf = Regex.Match(l, @"^if\s+(.+?)\s+then$");
            if (mIf.Success)
            {
                sb.AppendLine($"{pad(indent)}if {translateCond(mIf.Groups[1].Value, locals, eventVar, "lua")}:");
                indent++;
                closeHooks.Push(null);
                i++;
                continue;
            }

            if (l == "else")
            {
                indent = Math.Max(1, indent - 1);
                sb.AppendLine($"{pad(indent)}else:");
                indent++;
                i++;
                continue;
            }

            var mNumFor = Regex.Match(l, @"^for\s+(\w+)\s*=\s*([^,]+),\s*([^,\s]+)(?:\s*,\s*([^\s]+))?\s+do$");
            if (mNumFor.Success)
            {
                string v = mNumFor.Groups[1].Value;
                string sVal = translateExpr(mNumFor.Groups[2].Value, locals, eventVar, "lua");
                string eVal = translateExpr(mNumFor.Groups[3].Value, locals, eventVar, "lua");
                string step = mNumFor.Groups[4].Success ? translateExpr(mNumFor.Groups[4].Value, locals, eventVar, "lua") : "1";
                locals.Add(v);
                sb.AppendLine($"{pad(indent)}set {{_{v}}} to {sVal}");
                sb.AppendLine($"{pad(indent)}while {{_{v}}} <= {eVal}:");
                indent++;
                closeHooks.Push($"add {step} to {{_{v}}}");
                i++;
                continue;
            }

            var mFor = Regex.Match(l, @"^for\s+\w+\s*,\s*(\w+)\s+in\s+ipairs\((.+)\)\s+do$");
            if (mFor.Success)
            {
                string v = mFor.Groups[1].Value;
                string col = mFor.Groups[2].Value.ToLowerInvariant();
                string loopHdr = col.Contains("alive") ? "loop all alive players:" : "loop all players:";
                locals.Add(v);
                sb.AppendLine($"{pad(indent)}{loopHdr}");
                indent++;
                sb.AppendLine($"{pad(indent)}set {{_{v}}} to loop-player");
                closeHooks.Push(null);
                i++;
                continue;
            }

            var mWhile = Regex.Match(l, @"^while\s+(.+?)\s+do$");
            if (mWhile.Success)
            {
                sb.AppendLine($"{pad(indent)}while {translateCond(mWhile.Groups[1].Value, locals, eventVar, "lua")}:");
                indent++;
                closeHooks.Push(null);
                i++;
                continue;
            }

            var mSimple = Regex.Match(l, @"^timer\.Simple\(\s*[""']([^""']+)[""']\s*,\s*function\s*\(\)$");
            if (mSimple.Success)
            {
                sb.AppendLine($"{pad(indent)}after {normalizeDuration(mSimple.Groups[1].Value)}:");
                indent++;
                closeHooks.Push(null);
                i++;
                continue;
            }

            if (l == "end" || l == "end)")
            {
                string? hook = closeHooks.Count > 0 ? closeHooks.Pop() : null;
                if (!string.IsNullOrEmpty(hook))
                    sb.AppendLine($"{pad(indent)}{hook}");
                indent = Math.Max(1, indent - 1);
                i++;
                continue;
            }

            string? tr = translateStatement(l, locals, eventVar, "lua");
            if (!string.IsNullOrEmpty(tr))
                sb.AppendLine($"{pad(indent)}{tr}");
            i++;
        }
    }

    private static string transpilePython(string src)
    {
        var raw = src.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
        var lines = new List<(int indent, string text)>();
        foreach (var r in raw)
        {
            string clean = stripLineComment(r, "#").TrimEnd();
            string trimmed = clean.TrimStart(' ', '\t');
            if (trimmed.Length == 0) continue;
            int ind = 0;
            foreach (char c in clean)
            {
                if (c == ' ') ind++;
                else if (c == '\t') ind += 4;
                else break;
            }
            lines.Add((ind, trimmed));
        }

        if (lines.Count > 0)
        {
            int minInd = lines.Min(x => x.indent);
            if (minInd > 0)
                lines = lines.Select(x => (x.indent - minInd, x.text)).ToList();
        }

        var sb = new StringBuilder();
        var decorators = new List<string>();
        var consts = new Dictionary<string, string>(StringComparer.Ordinal);
        int i = 0;

        while (i < lines.Count)
        {
            var (ind, text) = lines[i];
            if (ind == 0 && text.StartsWith('@'))
            {
                decorators.Add(text);
                i++;
                continue;
            }

            if (ind == 0 && text.StartsWith("def ") && text.EndsWith(':'))
            {
                var mDef = Regex.Match(text, @"^def\s+(\w+)\s*\(([^)]*)\):$");
                string fnName = mDef.Success ? mDef.Groups[1].Value : "fn";
                var pNames = mDef.Success ? splitArgs(mDef.Groups[2].Value) : new List<string>();
                string eventVar = pNames.Count > 0 ? pNames[0] : "";
                i++;

                var body = new List<(int indent, string text)>();
                while (i < lines.Count && lines[i].indent > 0)
                {
                    body.Add(lines[i]);
                    i++;
                }

                string? hdr = null;
                bool isCmd = false;
                bool isFn = false;
                foreach (var d in decorators)
                {
                    if (d.StartsWith("@event(") || d.StartsWith("@on(") || d.StartsWith("@pre_event("))
                    {
                        var mE = Regex.Match(d, @"[""']([^""']+)[""']");
                        string ev = mE.Success ? mapEventName(mE.Groups[1].Value) : mapEventName(fnName);
                        hdr = d.StartsWith("@pre_event") ? $"on pre {ev}:" : $"on {ev}:";
                    }
                    else if (d.StartsWith("@command("))
                    {
                        isCmd = true;
                        var mC = Regex.Match(d, @"@command\(\s*[""']([^""']+)[""'](.*)\)");
                        string name = mC.Success ? mC.Groups[1].Value : fnName;
                        var aliases = new List<string>();
                        if (mC.Success)
                            foreach (Match am in Regex.Matches(mC.Groups[2].Value, @"[""']([^""']+)[""']"))
                                aliases.Add(am.Groups[1].Value);
                        hdr = buildCommandHeader(name, aliases);
                    }
                    else if (d.StartsWith("@every("))
                    {
                        var mD = Regex.Match(d, @"[""']([^""']+)[""']");
                        hdr = $"every {normalizeDuration(mD.Success ? mD.Groups[1].Value : "10s")}:";
                    }
                    else if (d == "@on_tick") hdr = "every tick:";
                    else if (d == "@on_load") hdr = "on load:";
                    else if (d == "@on_unload") hdr = "on unload:";
                }
                decorators.Clear();

                if (hdr == null)
                {
                    isFn = true;
                    hdr = $"function \"{fnName}\":";
                }

                sb.AppendLine(hdr);
                var locals = emitConsts(sb, consts, "py");
                if (isCmd && pNames.Count > 0 && !pNames[0].Equals("sender", StringComparison.OrdinalIgnoreCase))
                {
                    locals.Add(pNames[0]);
                    sb.AppendLine($"{pad(1)}set {{_{pNames[0]}}} to sender");
                }
                if (isFn)
                {
                    for (int pi = 0; pi < pNames.Count; pi++)
                    {
                        locals.Add(pNames[pi]);
                        sb.AppendLine($"{pad(1)}set {{_{pNames[pi]}}} to arg {pi + 1}");
                    }
                }
                emitPythonBody(sb, body, 1, locals, isCmd || isFn ? "" : eventVar);
                sb.AppendLine();
                continue;
            }

            if (ind == 0)
            {
                var mTop = Regex.Match(text, @"^([A-Za-z_]\w*)\s*=\s*(.+)$");
                if (mTop.Success)
                    consts[mTop.Groups[1].Value] = mTop.Groups[2].Value.Trim();
            }
            i++;
        }

        return sb.ToString();
    }

    private static void emitPythonBody(StringBuilder sb, List<(int indent, string text)> body, int outBase, HashSet<string> locals, string eventVar)
    {
        if (body.Count == 0) return;
        var indStack = new Stack<int>();
        var closeHooks = new Stack<(int rawInd, int outLvl, string stmt)>();
        indStack.Push(body[0].indent);

        int getLevel(int rawInd)
        {
            while (indStack.Count > 1 && rawInd < indStack.Peek())
                indStack.Pop();
            if (rawInd > indStack.Peek())
                indStack.Push(rawInd);
            return outBase + indStack.Count - 1;
        }

        void flushHooks(int nextRawInd)
        {
            while (closeHooks.Count > 0 && nextRawInd <= closeHooks.Peek().rawInd)
            {
                var h = closeHooks.Pop();
                sb.AppendLine($"{pad(h.outLvl)}{h.stmt}");
            }
        }

        for (int i = 0; i < body.Count; i++)
        {
            var (ind, text) = body[i];
            flushHooks(ind);
            int level = getLevel(ind);

            var mIfOne = Regex.Match(text, @"^if\s+(.+?):\s+(.+)$");
            if (mIfOne.Success)
            {
                string cond = translateCond(mIfOne.Groups[1].Value, locals, eventVar, "py");
                string? act = translateStatement(mIfOne.Groups[2].Value, locals, eventVar, "py");
                if (!string.IsNullOrEmpty(act))
                    sb.AppendLine($"{pad(level)}if {cond} then {act}");
                continue;
            }

            var mIf = Regex.Match(text, @"^(elif|if)\s+(.+):$");
            if (mIf.Success)
            {
                string kw = mIf.Groups[1].Value == "elif" ? "else if" : "if";
                sb.AppendLine($"{pad(level)}{kw} {translateCond(mIf.Groups[2].Value, locals, eventVar, "py")}:");
                continue;
            }
            if (text == "else:")
            {
                sb.AppendLine($"{pad(level)}else:");
                continue;
            }
            var mWhile = Regex.Match(text, @"^while\s+(.+):$");
            if (mWhile.Success)
            {
                sb.AppendLine($"{pad(level)}while {translateCond(mWhile.Groups[1].Value, locals, eventVar, "py")}:");
                continue;
            }
            var mRange = Regex.Match(text, @"^for\s+(\w+)\s+in\s+range\((.+)\):$");
            if (mRange.Success)
            {
                string v = mRange.Groups[1].Value;
                var ra = splitArgs(mRange.Groups[2].Value);
                string sVal = ra.Count >= 2 ? translateExpr(ra[0], locals, eventVar, "py") : "0";
                string eVal = ra.Count >= 2 ? translateExpr(ra[1], locals, eventVar, "py") : translateExpr(ra[0], locals, eventVar, "py");
                string step = ra.Count >= 3 ? translateExpr(ra[2], locals, eventVar, "py") : "1";
                locals.Add(v);
                sb.AppendLine($"{pad(level)}set {{_{v}}} to {sVal}");
                sb.AppendLine($"{pad(level)}while {{_{v}}} < {eVal}:");
                closeHooks.Push((ind, level + 1, $"add {step} to {{_{v}}}"));
                continue;
            }
            var mFor = Regex.Match(text, @"^for\s+(\w+)\s+in\s+(.+):$");
            if (mFor.Success)
            {
                string v = mFor.Groups[1].Value;
                string col = mFor.Groups[2].Value.ToLowerInvariant();
                string loopHdr = col.Contains("alive") ? "loop all alive players:" : "loop all players:";
                locals.Add(v);
                sb.AppendLine($"{pad(level)}{loopHdr}");
                sb.AppendLine($"{pad(level + 1)}set {{_{v}}} to loop-player");
                continue;
            }
            var mAfter = Regex.Match(text, @"^after\(\s*[""']([^""']+)[""']\s*\):$");
            if (mAfter.Success)
            {
                sb.AppendLine($"{pad(level)}after {normalizeDuration(mAfter.Groups[1].Value)}:");
                continue;
            }

            string? tr = translateStatement(text, locals, eventVar, "py");
            if (!string.IsNullOrEmpty(tr))
                sb.AppendLine($"{pad(level)}{tr}");
        }
        flushHooks(-1);
    }

    private static string normalizeDuration(string raw)
    {
        string s = raw.Trim().ToLowerInvariant();
        if (s.EndsWith("ms"))
            return $"{(double.TryParse(s[..^2], out var ms) ? ms / 1000.0 : 1)} seconds";
        if (s.EndsWith('s') && !s.EndsWith("seconds") && !s.EndsWith("second"))
            return s[..^1] + " seconds";
        if (s.EndsWith('m') && !s.EndsWith("minutes") && !s.EndsWith("minute"))
            return s[..^1] + " minutes";
        return s;
    }
}
