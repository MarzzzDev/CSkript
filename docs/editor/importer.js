window.importCSkriptToNodes = function (source, api) {
    const { addNode, connect, clearAll } = api;
    const rawLines = String(source || "").replace(/\r\n/g, "\n").split("\n");
    const lines = [];
    for (const raw of rawLines) {
        const trimmed = raw.trim();
        if (!trimmed || trimmed.startsWith("#")) continue;
        const indent = raw.match(/^\s*/)[0].replace(/\t/g, "    ").length;
        lines.push({ indent, text: trimmed });
    }

    function parseBlock(idx, minIndent) {
        const list = [];
        while (idx < lines.length && lines[idx].indent >= minIndent) {
            const cur = lines[idx];
            if (cur.indent > minIndent) { idx++; continue; }
            const item = { text: cur.text, children: [], elseChildren: [] };
            idx++;
            if (cur.text.endsWith(":") && idx < lines.length && lines[idx].indent > cur.indent) {
                const sub = parseBlock(idx, lines[idx].indent);
                item.children = sub.list;
                idx = sub.idx;
            }
            if (item.text.toLowerCase().startsWith("if ") && idx < lines.length && lines[idx].indent === cur.indent && lines[idx].text.toLowerCase() === "else:") {
                idx++;
                if (idx < lines.length && lines[idx].indent > cur.indent) {
                    const sub = parseBlock(idx, lines[idx].indent);
                    item.elseChildren = sub.list;
                    idx = sub.idx;
                }
            }
            list.push(item);
        }
        return { list, idx };
    }

    function makeTrigger(header, x, y) {
        const h = header.slice(0, -1).trim();
        const low = h.toLowerCase();
        let m;
        if ((m = h.match(/^command\s+"([^"]+)"(?:\s+with\s+aliases\s+(.+))?$/i))) {
            const al = m[2] ? m[2].replace(/"/g, "") : "";
            return addNode("event_command", x, y, { name: m[1], aliases: al });
        }
        if ((m = h.match(/^every\s+([^\s]+)\s+seconds?$/i))) {
            return addNode("event_every", x, y, { sec: m[1] });
        }
        if ((m = h.match(/^function\s+"([^"]+)"$/i))) {
            return addNode("event_function", x, y, { name: m[1] });
        }
        if ((m = h.match(/^on\s+command\s+"([^"]+)"$/i))) {
            return addNode("event_on_cmd", x, y, { cmd: m[1] });
        }
        if ((m = h.match(/^on\s+custom\s+event\s+"([^"]+)"$/i))) {
            return addNode("event_custom", x, y, { name: m[1] });
        }
        if ((m = h.match(/^on\s+entity\s+output\s+"([^"]+)"\s+of\s+"([^"]+)"$/i))) {
            return addNode("event_output", x, y, { out: m[1], cls: m[2] });
        }
        if (ENGINE_LISTENERS.includes(low)) {
            return addNode("event_listener", x, y, { listener: low });
        }
        if ((m = h.match(/^(on\s+pre|on)\s+(.+)$/i))) {
            const evName = m[2].trim().toLowerCase();
            if (GAME_EVENTS.includes(evName)) {
                return addNode("event_game", x, y, { phase: m[1].toLowerCase(), event: evName });
            }
            return addNode("event_listener", x, y, { listener: low });
        }
        return null;
    }

    function makeLeaf(text, x, y) {
        const low = text.toLowerCase();
        let m;
        if (["stop", "break", "continue", "cancel event", "cancel damage", "cancel chat", "cancel command", "dont broadcast"].includes(low)) {
            return addNode("flow_ctrl", x, y, { kind: low });
        }
        if ((m = text.match(/^return\s+(.+)$/i))) return addNode("flow_return", x, y, {}, { val: m[1] });
        if ((m = text.match(/^call\s+"([^"]+)"(?:\s+with\s+(.+))?$/i))) return addNode("flow_call", x, y, { fn: m[1] }, { args: m[2] || "" });
        if ((m = text.match(/^set\s+\{-([^:}]+)::%(.+)'s\s+slot%\}\s+to\s+(.+)$/i))) {
            return addNode("act_set_pvar", x, y, { name: m[1] }, { player: m[2], val: m[3] });
        }
        if ((m = text.match(/^delete\s+\{-([^:}]+)::%(.+)'s\s+slot%\}$/i))) {
            return addNode("act_del_pvar", x, y, { name: m[1] }, { player: m[2] });
        }
        if ((m = text.match(/^set\s+(\{[^}]+\})\s+to\s+(.+)$/i))) {
            return addNode("act_set_var", x, y, { var: m[1] }, { val: m[2] });
        }
        if ((m = text.match(/^delete\s+(\{[^}]+\})$/i))) {
            return addNode("act_del_var", x, y, { var: m[1] });
        }
        if ((m = text.match(/^set\s+(.+)'s\s+([a-z ]+?)\s+to\s+(.+)$/i)) && PROPS.includes(m[2].trim().toLowerCase())) {
            return addNode("act_set_prop", x, y, { prop: m[2].trim().toLowerCase() }, { target: m[1], val: m[3] });
        }
        if ((m = text.match(/^color\s+(.+?)\s+(\S+)\s+(\S+)\s+(\S+)(?:\s+(.+))?$/i))) {
            return addNode("act_color", x, y, {}, { target: m[1], r: m[2], g: m[3], b: m[4], a: m[5] || "255" });
        }
        if ((m = text.match(/^glow\s+(.+?)\s+(\S+)\s+for\s+(all|enemies|teammates)$/i))) {
            return addNode("act_glow", x, y, { color: m[2], scope: m[3].toLowerCase() }, { target: m[1] });
        }
        if ((m = text.match(/^unglow\s+(.+)$/i))) return addNode("act_unglow", x, y, {}, { target: m[1] });
        if ((m = text.match(/^(hide|show)\s+(.+?)\s+(?:from|to)\s+(all|enemies|teammates)$/i))) {
            return addNode("act_vis", x, y, { act: m[1].toLowerCase(), scope: m[3].toLowerCase() }, { target: m[2] });
        }
        if ((m = text.match(/^scale\s+(.+?)\s+to\s+(.+)$/i))) return addNode("act_scale", x, y, {}, { target: m[1], val: m[2] });
        if ((m = text.match(/^send\s+(center html|center alert|center|chat|console)\s+(.+?)\s+to\s+(.+)$/i))) {
            return addNode("act_send", x, y, { mode: m[1].toLowerCase() }, { msg: m[2], target: m[3] });
        }
        if ((m = text.match(/^broadcast\s+(.+)$/i))) return addNode("act_broadcast", x, y, {}, { msg: m[1] });
        if ((m = text.match(/^print\s+(.+)$/i))) return addNode("act_print", x, y, {}, { msg: m[1] });
        if ((m = text.match(/^give\s+named\s+item\s+(.+?)\s+to\s+(.+)$/i))) return addNode("act_give", x, y, {}, { item: m[1], target: m[2] });
        if ((m = text.match(/^spawn\s+(prop|entity|particle)\s+(.+?)\s+at\s+(.+)$/i))) {
            return addNode("act_spawn", x, y, { kind: m[1].toLowerCase() }, { path: m[2], pos: m[3] });
        }
        if ((m = text.match(/^teleport\s+(.+?)\s+to\s+(.+?)(?:\s+with\s+angles\s+(.+?))?(?:\s+(?:and|with)\s+velocity\s+(.+))?$/i))) {
            return addNode("act_teleport", x, y, {}, { target: m[1], pos: m[2], ang: m[3] || "", vel: m[4] || "" });
        }
        if ((m = text.match(/^remove\s+(.+)$/i))) return addNode("act_remove_ent", x, y, {}, { ent: m[1] });
        if ((m = text.match(/^precache\s+(.+)$/i))) return addNode("act_precache", x, y, {}, { path: m[1] });
        if ((m = text.match(/^execute\s+command\s+(.+)$/i))) return addNode("act_exec", x, y, {}, { cmd: m[1] });
        return addNode("act_raw", x, y, { code: text });
    }

    function buildChain(stmts, parentNode, parentPin, x, y) {
        let curParent = parentNode;
        let curPin = parentPin;
        let cx = x;
        let maxY = y;

        for (const s of stmts) {
            const h = s.text.endsWith(":") ? s.text.slice(0, -1).trim() : s.text;
            let node = null, nextPin = "exec", m;

            if (s.text.endsWith(":") && (m = h.match(/^if\s+(.+?)(?:\s+then)?$/i))) {
                node = addNode("flow_branch", cx, y, {}, { cond: m[1] });
                connect(curParent.id, curPin, node.id, "exec", true);
                const r1 = buildChain(s.children, node, "true", cx + 250, y);
                maxY = Math.max(maxY, r1.maxY);
                if (s.elseChildren.length) {
                    const r2 = buildChain(s.elseChildren, node, "false", cx + 250, r1.maxY + 130);
                    maxY = Math.max(maxY, r2.maxY);
                }
                cx = Math.max(cx + 260, r1.maxX + 60);
                curParent = node;
                curPin = "next";
                continue;
            }
            if (s.text.endsWith(":") && (m = h.match(/^loop\s+all\s+(.+)$/i))) {
                const scope = m[1].trim().toLowerCase();
                node = addNode("flow_loop_players", cx, y, { scope });
                connect(curParent.id, curPin, node.id, "exec", true);
                const r = buildChain(s.children, node, "body", cx + 250, y);
                maxY = Math.max(maxY, r.maxY);
                cx = r.maxX + 60;
                curParent = node;
                curPin = "done";
                continue;
            }
            if (s.text.endsWith(":") && (m = h.match(/^loop\s+(.+?)\s+times$/i))) {
                node = addNode("flow_loop_times", cx, y, {}, { count: m[1] });
                connect(curParent.id, curPin, node.id, "exec", true);
                const r = buildChain(s.children, node, "body", cx + 250, y);
                maxY = Math.max(maxY, r.maxY);
                cx = r.maxX + 60;
                curParent = node;
                curPin = "done";
                continue;
            }
            if (s.text.endsWith(":") && (m = h.match(/^after\s+(.+?)\s+seconds?$/i))) {
                node = addNode("flow_delay", cx, y, {}, { sec: m[1] });
                connect(curParent.id, curPin, node.id, "exec", true);
                const r = buildChain(s.children, node, "body", cx + 250, y);
                maxY = Math.max(maxY, r.maxY);
                cx = r.maxX + 60;
                curParent = node;
                curPin = "next";
                continue;
            }
            if (s.text.endsWith(":") && h.toLowerCase() === "on next frame") {
                node = addNode("flow_next_frame", cx, y);
                connect(curParent.id, curPin, node.id, "exec", true);
                const r = buildChain(s.children, node, "body", cx + 250, y);
                maxY = Math.max(maxY, r.maxY);
                cx = r.maxX + 60;
                curParent = node;
                curPin = "next";
                continue;
            }

            node = makeLeaf(s.text, cx, y);
            connect(curParent.id, curPin, node.id, "exec", true);
            curParent = node;
            curPin = nextPin;
            cx += 260;
        }
        return { maxX: cx, maxY };
    }

    const parsed = parseBlock(0, 0).list;
    clearAll(false);
    let y = 40;
    for (const top of parsed) {
        if (!top.text.endsWith(":")) continue;
        const trig = makeTrigger(top.text, 40, y);
        if (!trig) continue;
        const r = buildChain(top.children, trig, "exec", 290, y);
        y = r.maxY + 200;
    }
};
