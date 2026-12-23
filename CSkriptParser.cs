namespace CSkript;

public partial class CSkript
{
    private int loadScripts()
    {
        if (unloadTriggers.Count > 0)
            runUnloadTriggers();
        clearAllGlows();
        clearAllVisibility();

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
        options.Clear();
        fileOptions.Clear();
        registryNames.Clear();
        registries.Clear();
        exprCache.Clear();
        templateCache.Clear();

        int total = 0;
        var loadedFiles = new List<(string file, string text)>();

        foreach (var file in activeScriptFiles())
        {
            string text;
            try
            {
                text = File.ReadAllText(file);
                text = LangFrontend.Preprocess(file, text);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[{ModuleName}] could not read {file}: {ex.Message}");
                continue;
            }

            scanRegistries(text);
            loadedFiles.Add((file, text));
        }

        foreach (var (file, text) in loadedFiles)
        {
            List<Trigger> triggers;
            try
            {
                triggers = parseScript(Path.GetFileName(file), text);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[{ModuleName}] could not parse {file}: {ex.Message}");
                continue;
            }

            foreach (var trigger in triggers)
            {
                total++;
                switch (trigger.Kind)
                {
                    case TriggerKind.Tick: tickTriggers.Add(trigger); break;
                    case TriggerKind.Interval: intervalTriggers.Add(trigger); break;
                    case TriggerKind.Load: loadTriggers.Add(trigger); break;
                    case TriggerKind.Unload: unloadTriggers.Add(trigger); break;
                    case TriggerKind.Command:
                        commandTriggers[trigger.Name] = trigger;
                        if (trigger.Aliases != null)
                            foreach (var a in trigger.Aliases)
                                commandTriggers[a] = trigger;
                        break;
                    case TriggerKind.Function: functionTriggers[trigger.Name] = trigger; break;
                    case TriggerKind.StartTouch: startTouchTriggers.Add(trigger); break;
                    case TriggerKind.PreEvent:
                        addGroupedTrigger(preEventTriggers, trigger.Name, trigger);
                        break;
                    case TriggerKind.CommandListener:
                        addGroupedTrigger(commandListenerTriggers, trigger.Name, trigger);
                        break;
                    case TriggerKind.EntityOutput:
                        addGroupedTrigger(entityOutputTriggers, trigger.SecondaryName + "|" + trigger.Name, trigger);
                        break;
                    case TriggerKind.CustomEvent:
                        addGroupedTrigger(customEventTriggers, trigger.Name, trigger);
                        break;
                    case TriggerKind.Event:
                        addGroupedTrigger(eventTriggers, trigger.Name, trigger);
                        break;
                }
            }
        }

        int disabled = disabledFileCount();
        Console.WriteLine($"[{ModuleName}] loaded {total} trigger(s) from {loadedFiles.Count} script(s) ({disabled} disabled).");
        return total;
    }

    private static void addGroupedTrigger(Dictionary<string, List<Trigger>> map, string key, Trigger trigger)
    {
        if (!map.TryGetValue(key, out var list))
        {
            list = new List<Trigger>();
            map[key] = list;
        }
        list.Add(trigger);
    }

    private void scanRegistries(string text)
    {
        var raw = text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
        foreach (var rawLine in raw)
        {
            string line = rawLine.TrimStart(' ', '\t').TrimEnd();
            if (!line.StartsWith("register ", StringComparison.OrdinalIgnoreCase))
                continue;

            string rest = line.Substring("register ".Length);
            int with = rest.IndexOf(" with ", StringComparison.OrdinalIgnoreCase);
            if (with < 0)
                continue;

            string phrase = rest.Substring(0, with).Trim();
            if (phrase.Length > 0)
                registryNames.Add(Singularize(phrase));
        }
    }

    private List<Trigger> parseScript(string source, string text)
    {
        var triggers = new List<Trigger>();
        var raw = text.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');

        var lines = new List<(int indent, string text, int number)>();
        for (int i = 0; i < raw.Length; i++)
        {
            string trimmedRight = raw[i].TrimEnd();
            string noIndent = trimmedRight.TrimStart(' ', '\t');
            if (noIndent.Length == 0 || noIndent.StartsWith("#"))
                continue;

            int indent = 0;
            foreach (char c in trimmedRight)
            {
                if (c == ' ') indent++;
                else if (c == '\t') indent += 4;
                else break;
            }
            lines.Add((indent, noIndent, i + 1));
        }

        int idx = 0;
        while (idx < lines.Count)
        {
            var header = lines[idx];
            if (header.indent != 0)
            {
                Console.WriteLine($"[{ModuleName}] {source}:{header.number}: unexpected indentation");
                idx++;
                continue;
            }

            string head = header.text.EndsWith(":") ? header.text.Substring(0, header.text.Length - 1).Trim() : header.text.Trim();
            string lower = head.ToLower();
            idx++;

            var body = new List<(int indent, string text, int number)>();
            while (idx < lines.Count && lines[idx].indent > 0)
            {
                body.Add(lines[idx]);
                idx++;
            }

            if (lower == "options")
            {
                if (!fileOptions.TryGetValue(source, out var scoped))
                {
                    scoped = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    fileOptions[source] = scoped;
                }
                foreach (var optLine in body)
                {
                    int colon = optLine.text.IndexOf(':');
                    if (colon < 0) continue;
                    string key = optLine.text.Substring(0, colon).Trim();
                    string value = optLine.text.Substring(colon + 1).Trim();
                    scoped[key] = value;
                    options[key] = value;
                }
                continue;
            }

            if (lower.StartsWith("menu "))
            {
                parseMenuDef(source, head, body);
                continue;
            }

            var trigger = classifyTrigger(source, head, lower, header.number);
            if (trigger == null)
                continue;

            int bi = 0;
            trigger.Body = parseBlock(source, body, ref bi, body.Count > 0 ? body[0].indent : 0);
            triggers.Add(trigger);
        }

        return triggers;
    }

    private Trigger? classifyTrigger(string source, string rawHead, string head, int number)
    {
        var trigger = new Trigger { Line = number, Source = source };

        if (head == "every tick" || head == "on tick" || head == "tick")
            trigger.Kind = TriggerKind.Tick;
        else if (head == "on load" || head == "load")
            trigger.Kind = TriggerKind.Load;
        else if (head == "on unload" || head == "unload")
            trigger.Kind = TriggerKind.Unload;
        else if (head == "on start touch" || head == "on touch")
            trigger.Kind = TriggerKind.StartTouch;
        else if (head.StartsWith("command "))
        {
            trigger.Kind = TriggerKind.Command;
            string cmdSpec = rawHead.Substring("command ".Length).Trim();
            var (mainCmd, aliasPart) = SplitFirst(cmdSpec, " with aliases ");
            if (aliasPart == null) (mainCmd, aliasPart) = SplitFirst(cmdSpec, " aliases ");
            trigger.Name = stripQuotes(mainCmd).ToLower();
            if (aliasPart != null)
            {
                trigger.Aliases = new List<string>();
                foreach (var chunk in SplitCommas(aliasPart))
                {
                    string a = stripQuotes(chunk).ToLower();
                    if (a.Length > 0) trigger.Aliases.Add(a);
                }
            }
        }
        else if (head.StartsWith("function "))
        {
            trigger.Kind = TriggerKind.Function;
            trigger.Name = stripQuotes(rawHead.Substring("function ".Length).Trim()).ToLower();
        }
        else if (head.StartsWith("every "))
        {
            trigger.Kind = TriggerKind.Interval;
            trigger.Interval = parseDuration(head.Substring("every ".Length).Trim());
        }
        else if (head.StartsWith("on command "))
        {
            trigger.Kind = TriggerKind.CommandListener;
            trigger.Name = stripQuotes(rawHead.Substring("on command ".Length).Trim()).ToLower();
        }
        else if (head.StartsWith("on custom event "))
        {
            trigger.Kind = TriggerKind.CustomEvent;
            trigger.Name = stripQuotes(rawHead.Substring("on custom event ".Length).Trim()).ToLower();
        }
        else if (head.StartsWith("on entity output "))
        {
            string spec = rawHead.Substring("on entity output ".Length).Trim();
            var (outPart, clsPart) = SplitFirst(spec, " of ");
            if (clsPart == null)
            {
                Console.WriteLine($"[{ModuleName}] {source}:{number}: usage: on entity output \"<output>\" of \"<classname>\":");
                return null;
            }
            trigger.Kind = TriggerKind.EntityOutput;
            trigger.Name = stripQuotes(outPart);
            trigger.SecondaryName = stripQuotes(clsPart);
        }
        else if (head.StartsWith("on pre "))
        {
            string raw = head.Substring("on pre ".Length).Trim();
            string name = EventAliases.TryGetValue(raw, out var alias) ? alias : raw;
            if (!EventTypeByName.ContainsKey(name))
            {
                Console.WriteLine($"[{ModuleName}] {source}:{number}: unknown pre-event '{head}'");
                return null;
            }
            trigger.Kind = TriggerKind.PreEvent;
            trigger.Name = name;
        }
        else if (head.StartsWith("on "))
        {
            string raw = head.Substring(3).Trim();
            string name = EventAliases.TryGetValue(raw, out var alias) ? alias : raw;
            if (!EventTypeByName.ContainsKey(name) && !ListenerNames.Contains(name))
            {
                Console.WriteLine($"[{ModuleName}] {source}:{number}: unknown event '{head}'");
                return null;
            }
            trigger.Kind = TriggerKind.Event;
            trigger.Name = name;
        }
        else
        {
            Console.WriteLine($"[{ModuleName}] {source}:{number}: unknown event '{head}'");
            return null;
        }

        return trigger;
    }

    private void parseMenuDef(string source, string head, List<(int indent, string text, int number)> body)
    {
        var def = new MenuDef { Name = stripQuotes(head.Substring("menu ".Length).Trim()), Source = source };

        int baseIndent = body.Count > 0 ? body[0].indent : 0;
        int i = 0;
        while (i < body.Count)
        {
            var line = body[i];
            if (line.indent != baseIndent)
            {
                i++;
                continue;
            }

            string txt = line.text;
            string low = txt.ToLower();

            if (low.StartsWith("title"))
            {
                def.Title = stripQuotes(txt.Substring("title".Length).TrimStart(':', ' ').Trim());
                i++;
            }
            else if (low.StartsWith("option ") && txt.EndsWith(":"))
            {
                var opt = new MenuOption { Display = stripQuotes(txt.Substring("option ".Length, txt.Length - "option ".Length - 1).Trim()) };
                i++;
                int childIndent = i < body.Count ? body[i].indent : baseIndent + 1;
                if (childIndent > baseIndent)
                    opt.Body = parseBlock(source, body, ref i, childIndent);
                def.Options.Add(opt);
            }
            else
            {
                i++;
            }
        }

        menuDefs[def.Name] = def;
    }

    private static string stripQuotes(string s)
    {
        s = s.Trim();
        if (s.Length >= 2 && s.StartsWith("\"") && s.EndsWith("\""))
            return s.Substring(1, s.Length - 2);
        return s;
    }

    private static double parseDuration(string spec)
    {
        var parts = spec.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        double value = 1;
        if (parts.Length > 0 && double.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double parsed))
            value = parsed;
        string unit = parts.Length > 1 ? parts[^1].ToLower() : "second";
        if (unit.StartsWith("ms") || unit.StartsWith("milli")) return value / 1000.0;
        if (unit.StartsWith("tick")) return value * (1.0 / 64.0);
        if (unit.StartsWith("minute")) return value * 60.0;
        if (unit.StartsWith("hour")) return value * 3600.0;
        return value;
    }

    private static string stripTrailingThen(string cond)
    {
        if (cond.Length > 5 && cond.EndsWith(" then", StringComparison.OrdinalIgnoreCase))
            return cond.Substring(0, cond.Length - 5).TrimEnd();
        return cond;
    }

    private static Stmt makeLeaf(string body, int line)
    {
        string trimmed = body.Trim();
        int sp = trimmed.IndexOf(' ');
        string verb = (sp < 0 ? trimmed : trimmed.Substring(0, sp)).ToLower();
        string rest = sp < 0 ? "" : trimmed.Substring(sp + 1).Trim();
        return new Stmt { Kind = StmtKind.Leaf, Text = trimmed, Verb = verb, Rest = rest, Line = line };
    }

    private Stmt makeInlineStmt(string action, int line)
    {
        string trimmed = action.Trim();
        if (trimmed.StartsWith("if ", StringComparison.OrdinalIgnoreCase))
        {
            var (cond, inner) = SplitFirst(trimmed.Substring(3), " then ");
            if (inner != null && inner.Length > 0)
            {
                var nested = new Stmt { Kind = StmtKind.If, Text = cond, Cond = compileExpr(cond), Line = line };
                nested.Children.Add(makeInlineStmt(inner, line));
                return nested;
            }
        }
        return makeLeaf(trimmed, line);
    }

    private void attachBranch(List<Stmt> result, Stmt branch, string source)
    {
        if (result.Count > 0 && result[^1].Kind == StmtKind.If)
        {
            var owner = result[^1];
            owner.ElseBranches ??= new List<Stmt>();
            owner.ElseBranches.Add(branch);
            return;
        }
        Console.WriteLine($"[{ModuleName}] {source}:{branch.Line}: '{branch.Kind}' without matching 'if'");
    }

    private List<Stmt> parseBlock(string source, List<(int indent, string text, int number)> lines, ref int i, int indent)
    {
        var result = new List<Stmt>();

        while (i < lines.Count && lines[i].indent >= indent)
        {
            if (lines[i].indent > indent)
            {
                i++;
                continue;
            }

            var line = lines[i];
            string body = line.text;
            i++;

            if (body.EndsWith(":"))
            {
                string headerText = body.Substring(0, body.Length - 1).Trim();
                string headerLower = headerText.ToLower();
                var stmt = new Stmt { Line = line.number };

                if (headerLower.StartsWith("if "))
                {
                    stmt.Kind = StmtKind.If;
                    stmt.Text = stripTrailingThen(headerText.Substring(3).Trim());
                    stmt.Cond = compileExpr(stmt.Text);
                }
                else if (headerLower.StartsWith("else if "))
                {
                    stmt.Kind = StmtKind.ElseIf;
                    stmt.Text = stripTrailingThen(headerText.Substring(8).Trim());
                    stmt.Cond = compileExpr(stmt.Text);
                }
                else if (headerLower == "else")
                {
                    stmt.Kind = StmtKind.Else;
                }
                else if (headerLower.StartsWith("loop "))
                {
                    stmt.Kind = StmtKind.Loop;
                    stmt.Text = headerText.Substring(5).Trim();
                }
                else if (headerLower.StartsWith("while "))
                {
                    stmt.Kind = StmtKind.While;
                    stmt.Text = headerText.Substring(6).Trim();
                    stmt.Cond = compileExpr(stmt.Text);
                }
                else if (headerLower == "on next frame")
                {
                    stmt.Kind = StmtKind.NextFrame;
                }
                else if (headerLower == "on next world update")
                {
                    stmt.Kind = StmtKind.NextWorldUpdate;
                }
                else if (headerLower.StartsWith("run on tick "))
                {
                    stmt.Kind = StmtKind.RunOnTick;
                    stmt.Text = headerText.Substring("run on tick ".Length).Trim();
                    stmt.Cond = compileExpr(stmt.Text);
                }
                else if (headerLower.StartsWith("after "))
                {
                    stmt.Kind = StmtKind.After;
                    string durSpec = headerText.Substring("after ".Length).Trim();
                    double parsed = parseDuration(durSpec.ToLower());
                    if (durSpec.IndexOf('{') >= 0 || durSpec.IndexOf('%') >= 0 || durSpec.IndexOf('(') >= 0 || parsed <= 0)
                    {
                        stmt.Text = durSpec;
                        stmt.Delay = -1;
                    }
                    else
                    {
                        stmt.Delay = parsed;
                    }
                }
                else if (headerLower.StartsWith("start timer "))
                {
                    stmt.Kind = StmtKind.Timer;
                    stmt.Text = headerText.Substring("start timer ".Length).Trim();
                }
                else
                {
                    Console.WriteLine($"[{ModuleName}] {source}:{line.number}: unknown block '{headerText}'");
                    continue;
                }

                if (i < lines.Count && lines[i].indent > indent)
                    stmt.Children = parseBlock(source, lines, ref i, lines[i].indent);

                if (stmt.Kind == StmtKind.ElseIf || stmt.Kind == StmtKind.Else)
                    attachBranch(result, stmt, source);
                else
                    result.Add(stmt);
                continue;
            }

            string bodyLower = body.ToLower();

            if (bodyLower.StartsWith("if "))
            {
                if (bodyLower.EndsWith(" then"))
                {
                    string cond = body.Substring(3, body.Length - 3 - 5).Trim();
                    var stmt = new Stmt { Kind = StmtKind.If, Text = cond, Cond = compileExpr(cond), Line = line.number };
                    if (i < lines.Count && lines[i].indent > indent)
                        stmt.Children = parseBlock(source, lines, ref i, lines[i].indent);
                    result.Add(stmt);
                    continue;
                }

                var (condInline, action) = SplitFirst(body.Substring(3), " then ");
                if (action != null && action.Length > 0)
                {
                    var stmt = new Stmt { Kind = StmtKind.If, Text = condInline, Cond = compileExpr(condInline), Line = line.number };
                    stmt.Children.Add(makeInlineStmt(action, line.number));
                    result.Add(stmt);
                    continue;
                }
            }
            else if (bodyLower.StartsWith("else if "))
            {
                if (bodyLower.EndsWith(" then"))
                {
                    string cond = body.Substring(8, body.Length - 8 - 5).Trim();
                    var stmt = new Stmt { Kind = StmtKind.ElseIf, Text = cond, Cond = compileExpr(cond), Line = line.number };
                    if (i < lines.Count && lines[i].indent > indent)
                        stmt.Children = parseBlock(source, lines, ref i, lines[i].indent);
                    attachBranch(result, stmt, source);
                    continue;
                }

                var (condInline, action) = SplitFirst(body.Substring(8), " then ");
                if (action != null && action.Length > 0)
                {
                    var stmt = new Stmt { Kind = StmtKind.ElseIf, Text = condInline, Cond = compileExpr(condInline), Line = line.number };
                    stmt.Children.Add(makeInlineStmt(action, line.number));
                    attachBranch(result, stmt, source);
                    continue;
                }
            }
            else if (bodyLower == "else" && i < lines.Count && lines[i].indent > indent)
            {
                var stmt = new Stmt { Kind = StmtKind.Else, Line = line.number };
                stmt.Children = parseBlock(source, lines, ref i, lines[i].indent);
                attachBranch(result, stmt, source);
                continue;
            }
            else if (bodyLower.StartsWith("else "))
            {
                string action = body.Substring(5).Trim();
                if (action.Length > 0)
                {
                    var stmt = new Stmt { Kind = StmtKind.Else, Line = line.number };
                    stmt.Children.Add(makeInlineStmt(action, line.number));
                    attachBranch(result, stmt, source);
                    continue;
                }
            }

            result.Add(makeLeaf(body, line.number));
        }

        return result;
    }
}
