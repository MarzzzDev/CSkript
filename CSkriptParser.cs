namespace CSkript;

public partial class CSkript
{
    private int loadScripts()
    {
        tickTriggers.Clear();
        intervalTriggers.Clear();
        loadTriggers.Clear();
        startTouchTriggers.Clear();
        eventTriggers.Clear();
        commandTriggers.Clear();
        functionTriggers.Clear();
        menuDefs.Clear();
        options.Clear();
        registryNames.Clear();
        registries.Clear();

        int total = 0;

        foreach (var file in Directory.EnumerateFiles(scriptsDir, "*.cskript", SearchOption.AllDirectories))
        {
            string text;
            try
            {
                text = File.ReadAllText(file);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[{ModuleName}] could not read {file}: {ex.Message}");
                continue;
            }

            scanRegistries(text);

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
                    case TriggerKind.Command: commandTriggers[trigger.Name] = trigger; break;
                    case TriggerKind.Function: functionTriggers[trigger.Name] = trigger; break;
                    case TriggerKind.StartTouch: startTouchTriggers.Add(trigger); break;
                    case TriggerKind.Event:
                        if (!eventTriggers.TryGetValue(trigger.Name, out var list))
                        {
                            list = new List<Trigger>();
                            eventTriggers[trigger.Name] = list;
                        }
                        list.Add(trigger);
                        break;
                }
            }
        }

        Console.WriteLine($"[{ModuleName}] loaded {total} trigger(s).");
        return total;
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
                foreach (var optLine in body)
                {
                    int colon = optLine.text.IndexOf(':');
                    if (colon < 0) continue;
                    string key = optLine.text.Substring(0, colon).Trim();
                    string value = optLine.text.Substring(colon + 1).Trim();
                    options[key] = value;
                }
                continue;
            }

            if (lower.StartsWith("menu "))
            {
                parseMenuDef(source, head, body);
                continue;
            }

            var trigger = classifyTrigger(source, lower, header.number);
            if (trigger == null)
                continue;

            int bi = 0;
            trigger.Body = parseBlock(source, body, ref bi, body.Count > 0 ? body[0].indent : 0);
            triggers.Add(trigger);
        }

        return triggers;
    }

    private Trigger? classifyTrigger(string source, string head, int number)
    {
        var trigger = new Trigger { Line = number, Source = source };

        if (head == "every tick" || head == "on tick" || head == "tick")
            trigger.Kind = TriggerKind.Tick;
        else if (head == "on load" || head == "load")
            trigger.Kind = TriggerKind.Load;
        else if (head == "on start touch" || head == "on touch")
            trigger.Kind = TriggerKind.StartTouch;
        else if (head.StartsWith("command "))
        {
            trigger.Kind = TriggerKind.Command;
            trigger.Name = head.Substring("command ".Length).Trim().Trim('"');
        }
        else if (head.StartsWith("function "))
        {
            trigger.Kind = TriggerKind.Function;
            trigger.Name = head.Substring("function ".Length).Trim().Trim('"');
        }
        else if (head.StartsWith("every "))
        {
            trigger.Kind = TriggerKind.Interval;
            trigger.Interval = parseDuration(head.Substring("every ".Length).Trim());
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
        var def = new MenuDef { Name = stripQuotes(head.Substring("menu ".Length).Trim()) };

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
                    stmt.Text = headerText.Substring(3).Trim();
                }
                else if (headerLower.StartsWith("else if "))
                {
                    stmt.Kind = StmtKind.ElseIf;
                    stmt.Text = headerText.Substring(8).Trim();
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
                }
                else if (headerLower.StartsWith("after "))
                {
                    stmt.Kind = StmtKind.After;
                    stmt.Text = parseDuration(headerLower.Substring("after ".Length).Trim()).ToString(System.Globalization.CultureInfo.InvariantCulture);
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

                int childIndent = i < lines.Count ? lines[i].indent : indent + 1;
                if (childIndent > indent)
                    stmt.Children = parseBlock(source, lines, ref i, childIndent);

                result.Add(stmt);
            }
            else
            {
                result.Add(new Stmt { Kind = StmtKind.Leaf, Text = body, Line = line.number });
            }
        }

        return result;
    }
}
