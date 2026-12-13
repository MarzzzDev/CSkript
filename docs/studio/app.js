const canvasWrap = document.getElementById("canvasWrap");
const world = document.getElementById("world");
const nodesEl = document.getElementById("nodes");
const wiresSvg = document.getElementById("wires");
const codeOut = document.getElementById("codeOut");
const warnBar = document.getElementById("warnBar");
const picker = document.getElementById("picker");
const pickerSearch = document.getElementById("pickerSearch");
const pickerList = document.getElementById("pickerList");
const selBox = document.getElementById("selBox");
const zoomLbl = document.getElementById("zoomLbl");

const nodes = new Map();
let wires = [];
let nextId = 1;
const selected = new Set();
let pan = { x: 40, y: 40, zoom: 1 };
let dragWire = null;
let pickerPos = { x: 200, y: 200 };
let snapGrid = true;
let spaceDown = false;
let clipboard = null;

const undoStack = [];
const redoStack = [];
let skipHistory = false;

const STORAGE_KEY = "cskript_nodes_v2";
const EYE_SVG = '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.5"><path d="M1.5 8s2.5-4.5 6.5-4.5S14.5 8 14.5 8s-2.5 4.5-6.5 4.5S1.5 8 1.5 8z"/><circle cx="8" cy="8" r="2"/></svg>';

const snap = (v) => snapGrid ? Math.round(v / 12) * 12 : Math.round(v);

function fitInput(el) {
    el.style.width = Math.min(Math.max((el.value.length || 4) + 2, 7), 44) + "ch";
}

function updateTransform() {
    world.style.transform = `translate(${pan.x}px, ${pan.y}px) scale(${pan.zoom})`;
    zoomLbl.textContent = Math.round(pan.zoom * 100) + "%";
}

function toWorld(cx, cy) {
    const r = canvasWrap.getBoundingClientRect();
    return { x: (cx - r.left - pan.x) / pan.zoom, y: (cy - r.top - pan.y) / pan.zoom };
}

function serialize() {
    const list = [];
    for (const n of nodes.values()) {
        list.push({ id: n.id, type: n.type, x: n.x, y: n.y, fields: { ...n.fields }, vals: { ...n.vals } });
    }
    return { nextId, nodes: list, wires: wires.map(w => ({ ...w })) };
}

function pushHistory() {
    if (skipHistory) return;
    const snapStr = JSON.stringify(serialize());
    if (undoStack[undoStack.length - 1] === snapStr) return;
    undoStack.push(snapStr);
    if (undoStack.length > 60) undoStack.shift();
    redoStack.length = 0;
    try { localStorage.setItem(STORAGE_KEY, snapStr); } catch {}
}

function loadGraph(data, record = false) {
    skipHistory = true;
    clearAll(false);
    for (const item of data.nodes || []) {
        if (!NODE_DEFS[item.type]) continue;
        addNode(item.type, item.x, item.y, item.fields, item.vals, item.id);
    }
    nextId = Math.max(nextId, data.nextId || 1);
    for (const w of data.wires || []) {
        connect(w.fromNode, w.fromPin, w.toNode, w.toPin, true);
    }
    skipHistory = false;
    refreshPins();
    renderWires();
    compile();
    if (record) pushHistory();
}

function clearAll(record = true) {
    nodes.clear();
    wires = [];
    selected.clear();
    nodesEl.innerHTML = "";
    wiresSvg.innerHTML = "";
    nextId = 1;
    if (record) {
        compile();
        pushHistory();
    }
}

function setSelection(ids) {
    for (const id of selected) nodes.get(id)?.el.classList.remove("selected");
    selected.clear();
    for (const id of ids) {
        if (nodes.has(id)) {
            selected.add(id);
            nodes.get(id).el.classList.add("selected");
        }
    }
}

function addNode(type, x, y, fields = {}, vals = {}, forcedId = null) {
    const def = NODE_DEFS[type];
    if (!def) return null;
    const id = forcedId ?? nextId++;
    if (id >= nextId) nextId = id + 1;

    const node = {
        id,
        type,
        def,
        x: snap(x),
        y: snap(y),
        fields: {},
        vals: {},
        pins: {}
    };
    (def.fields || []).forEach(f => { node.fields[f.id] = fields[f.id] ?? f.def ?? ""; });
    (def.ins || []).forEach(p => { if (p.type === "data") node.vals[p.id] = vals[p.id] ?? p.def ?? ""; });

    const el = document.createElement("div");
    el.className = "node";
    el.style.left = node.x + "px";
    el.style.top = node.y + "px";

    const head = document.createElement("div");
    head.className = `node-head ${def.kind}`;
    const titleSpan = document.createElement("span");
    titleSpan.textContent = def.title;
    head.appendChild(titleSpan);

    if (def.eye) {
        const eyeBtn = document.createElement("button");
        eyeBtn.className = "eye-btn";
        eyeBtn.title = "Preview in 3D";
        eyeBtn.innerHTML = EYE_SVG;
        eyeBtn.addEventListener("mousedown", e => e.stopPropagation());
        eyeBtn.addEventListener("click", (e) => {
            e.stopPropagation();
            document.querySelectorAll(".eye-btn.active").forEach(b => b.classList.remove("active"));
            eyeBtn.classList.add("active");
            refreshPreviewFor(node);
        });
        head.appendChild(eyeBtn);
    }

    head.addEventListener("mousedown", (e) => {
        if (e.button !== 0) return;
        e.stopPropagation();
        if (e.shiftKey) {
            if (selected.has(id)) { selected.delete(id); el.classList.remove("selected"); }
            else { selected.add(id); el.classList.add("selected"); }
        } else if (!selected.has(id)) {
            setSelection([id]);
        }

        const start = toWorld(e.clientX, e.clientY);
        const origins = [...selected].map(sid => {
            const sn = nodes.get(sid);
            return { n: sn, ox: sn.x, oy: sn.y };
        });
        let moved = false;
        const onMove = (ev) => {
            const p = toWorld(ev.clientX, ev.clientY);
            const dx = p.x - start.x, dy = p.y - start.y;
            if (Math.abs(dx) > 1 || Math.abs(dy) > 1) moved = true;
            for (const o of origins) {
                o.n.x = snap(o.ox + dx);
                o.n.y = snap(o.oy + dy);
                o.n.el.style.left = o.n.x + "px";
                o.n.el.style.top = o.n.y + "px";
            }
            renderWires();
        };
        const onUp = () => {
            window.removeEventListener("mousemove", onMove);
            window.removeEventListener("mouseup", onUp);
            if (moved) pushHistory();
        };
        window.addEventListener("mousemove", onMove);
        window.addEventListener("mouseup", onUp);
    });
    el.appendChild(head);

    if (def.fields && def.fields.length) {
        const fbox = document.createElement("div");
        fbox.className = "node-fields";
        for (const f of def.fields) {
            const row = document.createElement("div");
            row.className = "node-field";
            if (f.label) {
                const lbl = document.createElement("span");
                lbl.className = "pin-label";
                lbl.textContent = f.label;
                row.appendChild(lbl);
            }
            if (f.type === "select") {
                const sel = document.createElement("select");
                sel.className = "pin-sel";
                for (const opt of f.options) {
                    const o = document.createElement("option");
                    o.value = opt;
                    o.textContent = opt;
                    if (opt === node.fields[f.id]) o.selected = true;
                    sel.appendChild(o);
                }
                sel.addEventListener("mousedown", e => e.stopPropagation());
                sel.addEventListener("change", () => {
                    node.fields[f.id] = sel.value;
                    onGraphMutated();
                });
                row.appendChild(sel);
            } else {
                const inp = document.createElement("input");
                inp.className = "pin-in";
                inp.value = node.fields[f.id];
                inp.spellcheck = false;
                fitInput(inp);
                inp.addEventListener("mousedown", e => e.stopPropagation());
                inp.addEventListener("input", () => {
                    node.fields[f.id] = inp.value;
                    fitInput(inp);
                    renderWires();
                    compile();
                    refreshActivePreview();
                });
                inp.addEventListener("change", () => pushHistory());
                row.appendChild(inp);
            }
            fbox.appendChild(row);
        }
        el.appendChild(fbox);
    }

    if ((def.ins && def.ins.length) || (def.outs && def.outs.length)) {
        const body = document.createElement("div");
        body.className = "node-body";

        const inCol = document.createElement("div");
        inCol.className = "pin-col in";
        for (const p of def.ins || []) {
            const row = document.createElement("div");
            row.className = "pin-row";
            const dot = makePin(id, p.id, "in", p.type);
            row.appendChild(dot);

            if (p.label) {
                const lbl = document.createElement("span");
                lbl.className = "pin-label";
                lbl.textContent = p.label;
                row.appendChild(lbl);
            }

            let inp = null;
            if (p.type === "data") {
                inp = document.createElement("input");
                inp.className = "pin-in";
                inp.value = node.vals[p.id];
                inp.spellcheck = false;
                fitInput(inp);
                inp.addEventListener("mousedown", e => e.stopPropagation());
                inp.addEventListener("input", () => {
                    node.vals[p.id] = inp.value;
                    fitInput(inp);
                    renderWires();
                    compile();
                    refreshActivePreview();
                });
                inp.addEventListener("change", () => pushHistory());
                row.appendChild(inp);

                if (p.asset) {
                    const pickBtn = document.createElement("button");
                    pickBtn.className = "pick-btn";
                    pickBtn.textContent = "...";
                    pickBtn.title = "Browse CS2 assets";
                    pickBtn.addEventListener("mousedown", e => e.stopPropagation());
                    pickBtn.addEventListener("click", (e) => {
                        e.stopPropagation();
                        const cat = node.type === "act_spawn" && node.fields.kind === "particle" ? "particles" : p.asset;
                        window.CSK_PREVIEW?.openAssetPicker(cat, (picked) => {
                            inp.value = `"${picked}"`;
                            node.vals[p.id] = inp.value;
                            fitInput(inp);
                            renderWires();
                            compile();
                            refreshActivePreview();
                            pushHistory();
                        });
                    });
                    row.appendChild(pickBtn);
                }
            }
            node.pins[`in:${p.id}`] = { dot, inp, ptype: p.type };
            inCol.appendChild(row);
        }

        const outCol = document.createElement("div");
        outCol.className = "pin-col out";
        for (const p of def.outs || []) {
            const row = document.createElement("div");
            row.className = "pin-row";
            const dot = makePin(id, p.id, "out", p.type);
            row.appendChild(dot);
            if (p.label) {
                const lbl = document.createElement("span");
                lbl.className = "pin-label";
                lbl.textContent = p.label;
                row.appendChild(lbl);
            }
            node.pins[`out:${p.id}`] = { dot, ptype: p.type };
            outCol.appendChild(row);
        }

        body.appendChild(inCol);
        body.appendChild(outCol);
        el.appendChild(body);
    }

    el.addEventListener("mousedown", (e) => {
        if (e.button === 0 && !e.shiftKey && !selected.has(id)) setSelection([id]);
    });

    node.el = el;
    nodes.set(id, node);
    nodesEl.appendChild(el);
    compile();
    if (!skipHistory) pushHistory();
    return node;
}

function makePin(nodeId, pinId, dir, ptype) {
    const dot = document.createElement("div");
    dot.className = `pin ${ptype}`;
    dot.dataset.node = nodeId;
    dot.dataset.pin = pinId;
    dot.dataset.dir = dir;
    dot.dataset.ptype = ptype;

    dot.addEventListener("dblclick", (e) => {
        e.stopPropagation();
        wires = wires.filter(w => !(dir === "out" ? (w.fromNode === nodeId && w.fromPin === pinId) : (w.toNode === nodeId && w.toPin === pinId)));
        onGraphMutated();
    });

    dot.addEventListener("mousedown", (e) => {
        if (e.button !== 0) return;
        e.stopPropagation();
        const pt = pinCenter(nodeId, dir, pinId);
        dragWire = { nodeId, pinId, dir, ptype, x1: pt.x, y1: pt.y, x2: pt.x, y2: pt.y };

        const onMove = (ev) => {
            const wp = toWorld(ev.clientX, ev.clientY);
            dragWire.x2 = wp.x;
            dragWire.y2 = wp.y;
            renderWires();
        };
        const onUp = (ev) => {
            window.removeEventListener("mousemove", onMove);
            window.removeEventListener("mouseup", onUp);
            const hit = document.elementFromPoint(ev.clientX, ev.clientY);
            if (hit?.classList.contains("pin")) {
                const tn = Number(hit.dataset.node), tp = hit.dataset.pin, td = hit.dataset.dir;
                if (dragWire.dir === "out" && td === "in") connect(dragWire.nodeId, dragWire.pinId, tn, tp);
                else if (dragWire.dir === "in" && td === "out") connect(tn, tp, dragWire.nodeId, dragWire.pinId);
            }
            dragWire = null;
            renderWires();
        };
        window.addEventListener("mousemove", onMove);
        window.addEventListener("mouseup", onUp);
    });
    return dot;
}

function connect(fromNode, fromPin, toNode, toPin, silent = false) {
    if (fromNode === toNode) return;
    const a = nodes.get(fromNode)?.pins[`out:${fromPin}`];
    const b = nodes.get(toNode)?.pins[`in:${toPin}`];
    if (!a || !b || a.ptype !== b.ptype) return;

    if (a.ptype === "exec") wires = wires.filter(w => !(w.fromNode === fromNode && w.fromPin === fromPin));
    else wires = wires.filter(w => !(w.toNode === toNode && w.toPin === toPin));

    wires.push({ fromNode, fromPin, toNode, toPin, type: a.ptype });
    if (!silent) onGraphMutated();
}

function removeSelected() {
    if (!selected.size) return;
    for (const id of selected) {
        nodes.get(id)?.el.remove();
        nodes.delete(id);
        wires = wires.filter(w => w.fromNode !== id && w.toNode !== id);
    }
    selected.clear();
    onGraphMutated();
}

function duplicateNodes(ids, dx = 36, dy = 36) {
    const idList = [...ids].filter(id => nodes.has(id));
    if (!idList.length) return;
    skipHistory = true;
    const map = new Map();
    for (const id of idList) {
        const src = nodes.get(id);
        const copy = addNode(src.type, src.x + dx, src.y + dy, { ...src.fields }, { ...src.vals });
        map.set(id, copy.id);
    }
    for (const w of [...wires]) {
        if (map.has(w.fromNode) && map.has(w.toNode)) {
            connect(map.get(w.fromNode), w.fromPin, map.get(w.toNode), w.toPin, true);
        }
    }
    skipHistory = false;
    setSelection([...map.values()]);
    onGraphMutated();
}

function onGraphMutated() {
    refreshPins();
    renderWires();
    compile();
    refreshActivePreview();
    pushHistory();
}

function refreshPins() {
    for (const n of nodes.values()) {
        for (const [key, entry] of Object.entries(n.pins)) {
            const [dir, pid] = key.split(":");
            const conn = wires.some(w => dir === "out" ? (w.fromNode === n.id && w.fromPin === pid) : (w.toNode === n.id && w.toPin === pid));
            entry.dot.classList.toggle("connected", conn);
            if (entry.inp) entry.inp.style.display = conn ? "none" : "";
        }
    }
}

function pinCenter(nodeId, dir, pinId) {
    const entry = nodes.get(nodeId)?.pins[`${dir}:${pinId}`];
    if (!entry) return { x: 0, y: 0 };
    const pr = entry.dot.getBoundingClientRect();
    const cr = canvasWrap.getBoundingClientRect();
    return {
        x: (pr.left + pr.width / 2 - cr.left - pan.x) / pan.zoom,
        y: (pr.top + pr.height / 2 - cr.top - pan.y) / pan.zoom
    };
}

function curve(x1, y1, x2, y2) {
    const ox = 5000, oy = 5000;
    const dx = Math.max(40, Math.abs(x2 - x1) * 0.5);
    return `M ${x1 + ox} ${y1 + oy} C ${x1 + ox + dx} ${y1 + oy}, ${x2 + ox - dx} ${y2 + oy}, ${x2 + ox} ${y2 + oy}`;
}

function renderWires() {
    wiresSvg.innerHTML = "";
    for (let i = 0; i < wires.length; i++) {
        const w = wires[i];
        const a = pinCenter(w.fromNode, "out", w.fromPin);
        const b = pinCenter(w.toNode, "in", w.toPin);
        const path = document.createElementNS("http://www.w3.org/2000/svg", "path");
        path.setAttribute("d", curve(a.x, a.y, b.x, b.y));
        path.setAttribute("class", `wire ${w.type}`);
        path.addEventListener("click", () => {
            wires.splice(i, 1);
            onGraphMutated();
        });
        wiresSvg.appendChild(path);
    }
    if (dragWire) {
        const path = document.createElementNS("http://www.w3.org/2000/svg", "path");
        const x1 = dragWire.dir === "out" ? dragWire.x1 : dragWire.x2;
        const y1 = dragWire.dir === "out" ? dragWire.y1 : dragWire.y2;
        const x2 = dragWire.dir === "out" ? dragWire.x2 : dragWire.x1;
        const y2 = dragWire.dir === "out" ? dragWire.y2 : dragWire.y1;
        path.setAttribute("d", curve(x1, y1, x2, y2));
        path.setAttribute("class", `wire ${dragWire.ptype}`);
        path.style.pointerEvents = "none";
        wiresSvg.appendChild(path);
    }
}

function getVal(n, pinId, fb = "") {
    const w = wires.find(x => x.toNode === n.id && x.toPin === pinId);
    if (w) {
        const src = nodes.get(w.fromNode);
        const outDef = src?.def.outs.find(p => p.id === w.fromPin);
        if (outDef?.eval) return outDef.eval({ val: getVal }, src);
        if (typeof outDef?.expr === "function") return outDef.expr(src);
        if (outDef?.expr) return outDef.expr;
    }
    const raw = n.vals[pinId];
    return raw !== undefined && raw !== "" ? raw : fb;
}

function compile() {
    const nextOf = (nid, pin = "exec") => {
        const w = wires.find(x => x.fromNode === nid && x.fromPin === pin);
        return w ? nodes.get(w.toNode) : null;
    };

    const reached = new Set();
    let steps = 0;
    let capped = false;
    const g = {
        val: getVal,
        chain(n, pin, ind) {
            let out = "";
            let cur = nextOf(n.id, pin);
            const seen = new Set();
            while (cur && !seen.has(cur.id)) {
                if (++steps > 600) { capped = true; break; }
                seen.add(cur.id);
                reached.add(cur.id);
                if (cur.def.emit) {
                    out += cur.def.emit(g, cur, ind);
                    break;
                }
                if (cur.def.stmt) out += ind + cur.def.stmt(g, cur) + "\n";
                cur = nextOf(cur.id, "exec");
            }
            return out;
        }
    };

    const blocks = [];
    for (const n of nodes.values()) {
        if (n.def.kind !== "event") continue;
        reached.add(n.id);
        const body = g.chain(n, "exec", "    ");
        blocks.push(n.def.header(n.fields) + "\n" + (body ? body.replace(/\n$/, "") : "    stop"));
    }

    codeOut.textContent = blocks.join("\n\n");

    const orphans = [];
    for (const n of nodes.values()) {
        if ((n.def.kind === "act" || n.def.kind === "flow") && !reached.has(n.id)) {
            orphans.push(n.def.title);
        }
    }
    const warns = [];
    if (capped) warns.push("Output truncated (graph branches exponentially)");
    if (orphans.length) warns.push(`Unconnected (wire exec ▶ to an Event): ${orphans.join(", ")}`);
    if (warns.length) {
        warnBar.hidden = false;
        warnBar.textContent = warns.join("\n");
    } else {
        warnBar.hidden = true;
    }
}

function resolveTargetModel(n) {
    const clean = (s) => String(s || "").trim().replace(/^["']|["']$/g, "");
    const tw = wires.find(x => x.toNode === n.id && (x.toPin === "target" || x.toPin === "ent"));
    if (tw) {
        const src = nodes.get(tw.fromNode);
        if (src?.type === "act_spawn") return clean(getVal(src, "path", "")) || "player";
        if (src?.type === "act_give") return clean(getVal(src, "item", "")) || "player";
        if (src?.type === "pure_prop" && src.fields.prop === "active weapon") return "weapon_ak47";
    }
    const targetExpr = clean(getVal(n, "target", "") || getVal(n, "ent", ""));
    let cur = n;
    const seen = new Set([n.id]);
    while (cur) {
        const ew = wires.find(x => x.toNode === cur.id && x.toPin === "exec");
        if (!ew || seen.has(ew.fromNode)) break;
        cur = nodes.get(ew.fromNode);
        seen.add(cur.id);
        if (targetExpr === "last spawned" && cur.type === "act_spawn") return clean(getVal(cur, "path", "")) || "player";
        if (cur.type === "act_set_prop" && cur.fields.prop === "model") {
            const m = clean(getVal(cur, "val", ""));
            if (m) return m;
        }
        if (cur.type === "act_give" && targetExpr.includes("weapon")) return clean(getVal(cur, "item", "")) || "player";
    }
    return "player";
}

function refreshPreviewFor(node) {
    if (!window.CSK_PREVIEW || !node) return;
    window.CSK_PREVIEW.previewNode(node, getVal, resolveTargetModel(node));
}

function refreshActivePreview() {
    const aid = window.CSK_PREVIEW?.getActiveNodeId?.();
    if (aid && nodes.has(aid)) refreshPreviewFor(nodes.get(aid));
}

function fitView() {
    if (!nodes.size) { pan = { x: 40, y: 40, zoom: 1 }; updateTransform(); renderWires(); return; }
    let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity;
    for (const n of nodes.values()) {
        minX = Math.min(minX, n.x);
        minY = Math.min(minY, n.y);
        maxX = Math.max(maxX, n.x + (n.el.offsetWidth || 200));
        maxY = Math.max(maxY, n.y + (n.el.offsetHeight || 100));
    }
    const r = canvasWrap.getBoundingClientRect();
    const pad = 48;
    const w = Math.max(maxX - minX, 1), h = Math.max(maxY - minY, 1);
    pan.zoom = Math.min(1.15, Math.max(0.4, Math.min((r.width - pad * 2) / w, (r.height - pad * 2) / h)));
    pan.x = (r.width - w * pan.zoom) / 2 - minX * pan.zoom;
    pan.y = (r.height - h * pan.zoom) / 2 - minY * pan.zoom;
    updateTransform();
    renderWires();
}

function openPicker(cx, cy) {
    pickerPos = toWorld(cx, cy);
    picker.style.left = Math.min(cx, window.innerWidth - 260) + "px";
    picker.style.top = Math.min(cy, window.innerHeight - 360) + "px";
    picker.hidden = false;
    pickerSearch.value = "";
    renderPicker("");
    pickerSearch.focus();
}

function closePicker() { picker.hidden = true; }

function renderPicker(q) {
    const query = q.trim().toLowerCase();
    pickerList.innerHTML = "";
    const byCat = new Map();
    for (const [type, def] of Object.entries(NODE_DEFS)) {
        if (query && !def.title.toLowerCase().includes(query) && !def.cat.toLowerCase().includes(query)) continue;
        if (!byCat.has(def.cat)) byCat.set(def.cat, []);
        byCat.get(def.cat).push([type, def]);
    }
    for (const [cat, items] of byCat) {
        const ch = document.createElement("div");
        ch.className = "pick-cat";
        ch.textContent = cat;
        pickerList.appendChild(ch);
        for (const [type, def] of items) {
            const it = document.createElement("div");
            it.className = "pick-item";
            it.textContent = def.title;
            it.addEventListener("click", () => {
                const n = addNode(type, pickerPos.x, pickerPos.y);
                if (n) setSelection([n.id]);
                closePicker();
            });
            pickerList.appendChild(it);
        }
    }
}

pickerSearch.addEventListener("input", () => renderPicker(pickerSearch.value));
pickerSearch.addEventListener("keydown", (e) => {
    if (e.key === "Escape") closePicker();
    if (e.key === "Enter") pickerList.querySelector(".pick-item")?.click();
});

canvasWrap.addEventListener("contextmenu", (e) => {
    e.preventDefault();
    openPicker(e.clientX, e.clientY);
});

canvasWrap.addEventListener("mousedown", (e) => {
    if (!picker.hidden && !picker.contains(e.target)) closePicker();
    if (e.target !== canvasWrap && e.target !== world) return;

    if (e.button === 1 || (e.button === 0 && spaceDown)) {
        e.preventDefault();
        const sx = e.clientX - pan.x, sy = e.clientY - pan.y;
        const onMove = (ev) => {
            pan.x = ev.clientX - sx;
            pan.y = ev.clientY - sy;
            updateTransform();
            renderWires();
        };
        const onUp = () => {
            window.removeEventListener("mousemove", onMove);
            window.removeEventListener("mouseup", onUp);
        };
        window.addEventListener("mousemove", onMove);
        window.addEventListener("mouseup", onUp);
        return;
    }

    if (e.button === 0) {
        if (!e.shiftKey) setSelection([]);
        const r = canvasWrap.getBoundingClientRect();
        const x0 = e.clientX - r.left, y0 = e.clientY - r.top;
        selBox.hidden = false;
        selBox.style.left = x0 + "px";
        selBox.style.top = y0 + "px";
        selBox.style.width = "0px";
        selBox.style.height = "0px";

        const onMove = (ev) => {
            const x1 = ev.clientX - r.left, y1 = ev.clientY - r.top;
            const lx = Math.min(x0, x1), ly = Math.min(y0, y1);
            const lw = Math.abs(x1 - x0), lh = Math.abs(y1 - y0);
            selBox.style.left = lx + "px";
            selBox.style.top = ly + "px";
            selBox.style.width = lw + "px";
            selBox.style.height = lh + "px";

            const hits = [];
            for (const n of nodes.values()) {
                const nr = n.el.getBoundingClientRect();
                const nx1 = nr.left - r.left, ny1 = nr.top - r.top;
                const nx2 = nr.right - r.left, ny2 = nr.bottom - r.top;
                if (nx2 >= lx && nx1 <= lx + lw && ny2 >= ly && ny1 <= ly + lh) hits.push(n.id);
            }
            setSelection(hits);
        };
        const onUp = () => {
            selBox.hidden = true;
            window.removeEventListener("mousemove", onMove);
            window.removeEventListener("mouseup", onUp);
        };
        window.addEventListener("mousemove", onMove);
        window.addEventListener("mouseup", onUp);
    }
});

canvasWrap.addEventListener("wheel", (e) => {
    e.preventDefault();
    const r = canvasWrap.getBoundingClientRect();
    const mx = e.clientX - r.left, my = e.clientY - r.top;
    const prev = pan.zoom;
    pan.zoom = Math.min(1.6, Math.max(0.35, pan.zoom * (e.deltaY < 0 ? 1.08 : 0.92)));
    const scale = pan.zoom / prev;
    pan.x = mx - (mx - pan.x) * scale;
    pan.y = my - (my - pan.y) * scale;
    updateTransform();
    renderWires();
}, { passive: false });

function undo() {
    if (undoStack.length <= 1) return;
    redoStack.push(undoStack.pop());
    loadGraph(JSON.parse(undoStack[undoStack.length - 1]), false);
}

function redo() {
    if (!redoStack.length) return;
    const next = redoStack.pop();
    undoStack.push(next);
    loadGraph(JSON.parse(next), false);
}

window.addEventListener("keydown", (e) => {
    if (e.code === "Space") spaceDown = true;
    const inField = document.activeElement && ["INPUT", "SELECT", "TEXTAREA"].includes(document.activeElement.tagName);
    if (inField) return;

    const ctrl = e.ctrlKey || e.metaKey;
    if (ctrl && e.key.toLowerCase() === "z") { e.preventDefault(); e.shiftKey ? redo() : undo(); }
    else if (ctrl && e.key.toLowerCase() === "y") { e.preventDefault(); redo(); }
    else if (ctrl && e.key.toLowerCase() === "d") { e.preventDefault(); duplicateNodes(selected); }
    else if (ctrl && e.key.toLowerCase() === "c" && selected.size) {
        const ids = new Set(selected);
        clipboard = {
            nodes: [...ids].map(id => {
                const n = nodes.get(id);
                return { id: n.id, type: n.type, x: n.x, y: n.y, fields: { ...n.fields }, vals: { ...n.vals } };
            }),
            wires: wires.filter(w => ids.has(w.fromNode) && ids.has(w.toNode)).map(w => ({ ...w }))
        };
    } else if (ctrl && e.key.toLowerCase() === "v" && clipboard) {
        e.preventDefault();
        skipHistory = true;
        const map = new Map();
        for (const item of clipboard.nodes) {
            const copy = addNode(item.type, item.x + 36, item.y + 36, item.fields, item.vals);
            map.set(item.id, copy.id);
        }
        for (const w of clipboard.wires) {
            if (map.has(w.fromNode) && map.has(w.toNode)) connect(map.get(w.fromNode), w.fromPin, map.get(w.toNode), w.toPin, true);
        }
        skipHistory = false;
        setSelection([...map.values()]);
        onGraphMutated();
    } else if (e.key === "Delete" || e.key === "Backspace") {
        removeSelected();
    } else if (e.key.toLowerCase() === "f") {
        fitView();
    } else if (e.key === "Escape") {
        closePicker();
        setSelection([]);
    }
});

window.addEventListener("keyup", (e) => { if (e.code === "Space") spaceDown = false; });

function loadTemplate(name) {
    skipHistory = true;
    clearAll(false);
    const fn = window.CSK_TEMPLATES?.[name];
    if (fn) fn({ addNode, connect });
    skipHistory = false;
    refreshPins();
    renderWires();
    compile();
    pushHistory();
    fitView();
}

document.getElementById("tplSelect").addEventListener("change", (e) => {
    if (!e.target.value) return;
    loadTemplate(e.target.value);
    e.target.value = "";
});

document.getElementById("btnSave").addEventListener("click", () => {
    const blob = new Blob([JSON.stringify(serialize(), null, 2)], { type: "application/json" });
    const a = document.createElement("a");
    a.href = URL.createObjectURL(blob);
    a.download = "script.cskgraph.json";
    a.click();
});

const fileLoad = document.getElementById("fileLoad");
document.getElementById("btnOpen").addEventListener("click", () => fileLoad.click());
fileLoad.addEventListener("change", () => {
    const f = fileLoad.files?.[0];
    if (!f) return;
    f.text().then(txt => {
        if (f.name.toLowerCase().endsWith(".json")) {
            loadGraph(JSON.parse(txt), true);
        } else if (window.importCSkriptToNodes) {
            skipHistory = true;
            window.importCSkriptToNodes(txt, { addNode, connect, clearAll });
            skipHistory = false;
            refreshPins();
            renderWires();
            compile();
            pushHistory();
        }
        fitView();
    }).catch(() => {});
    fileLoad.value = "";
});

document.getElementById("btnCopy").addEventListener("click", (e) => {
    navigator.clipboard.writeText(codeOut.textContent).then(() => {
        const btn = e.currentTarget;
        btn.textContent = "Copied";
        setTimeout(() => { btn.textContent = "Copy"; }, 1000);
    });
});

document.getElementById("btnDownload").addEventListener("click", () => {
    const blob = new Blob([codeOut.textContent], { type: "text/plain" });
    const a = document.createElement("a");
    a.href = URL.createObjectURL(blob);
    a.download = "script.cskript";
    a.click();
});

const TUT_STEPS = [
    {
        svg: `<svg viewBox="0 0 286 112" xmlns="http://www.w3.org/2000/svg">
            <rect x="86" y="14" width="114" height="84" fill="#202020" stroke="#444"/>
            <rect x="86" y="14" width="114" height="18" fill="#161616" stroke="#333"/>
            <text x="93" y="26" fill="#777" font-size="9" font-family="Segoe UI,sans-serif">Search nodes...</text>
            <rect x="87" y="34" width="112" height="18" fill="#2d3e50"/>
            <text x="94" y="46" fill="#fff" font-size="9.5" font-family="Segoe UI,sans-serif">On Game Event</text>
            <text x="94" y="64" fill="#bbb" font-size="9.5" font-family="Segoe UI,sans-serif">Set Property</text>
            <text x="94" y="82" fill="#bbb" font-size="9.5" font-family="Segoe UI,sans-serif">Color / Alpha</text>
            <polygon points="74,26 74,40 78,36 82,42 84,41 80,35 85,35" fill="#e5e5e5" stroke="#111" stroke-width="0.7"/>
        </svg>`,
        text: "<b>Right-click</b> to add nodes. Drag empty space to select, Space/MMB to pan, scroll to zoom."
    },
    {
        svg: `<svg viewBox="0 0 286 112" xmlns="http://www.w3.org/2000/svg">
            <rect x="14" y="22" width="102" height="68" fill="#232323" stroke="#3e3e3e"/>
            <rect x="14" y="22" width="102" height="18" fill="#472727"/>
            <text x="21" y="34" fill="#eee" font-size="9.5" font-family="Segoe UI,sans-serif">On Game Event</text>
            <polygon points="103,48 103,58 111,53" fill="#fff"/>
            <rect x="170" y="22" width="102" height="68" fill="#232323" stroke="#3e3e3e"/>
            <rect x="170" y="22" width="102" height="18" fill="#243344"/>
            <text x="177" y="34" fill="#eee" font-size="9.5" font-family="Segoe UI,sans-serif">Set Property</text>
            <polygon points="176,48 176,58 184,53" fill="#fff"/>
            <path d="M 111 53 C 138 53, 148 53, 176 53" fill="none" stroke="#e5e5e5" stroke-width="2.2"/>
        </svg>`,
        text: "<b>White triangle (&#9654;)</b> = execution order. Wire it from an Event to Actions so they run."
    },
    {
        svg: `<svg viewBox="0 0 286 112" xmlns="http://www.w3.org/2000/svg">
            <rect x="14" y="20" width="102" height="72" fill="#232323" stroke="#3e3e3e"/>
            <rect x="14" y="20" width="102" height="18" fill="#472727"/>
            <text x="21" y="32" fill="#eee" font-size="9.5" font-family="Segoe UI,sans-serif">On Game Event</text>
            <text x="68" y="64" fill="#aaa" font-size="9" font-family="Segoe UI,sans-serif">player</text>
            <circle cx="107" cy="61" r="4" fill="#7da6bd"/>
            <rect x="170" y="20" width="102" height="72" fill="#232323" stroke="#3e3e3e"/>
            <rect x="170" y="20" width="102" height="18" fill="#243344"/>
            <text x="177" y="32" fill="#eee" font-size="9.5" font-family="Segoe UI,sans-serif">Color / Alpha</text>
            <circle cx="179" cy="61" r="4" fill="#7da6bd"/>
            <text x="188" y="64" fill="#aaa" font-size="9" font-family="Segoe UI,sans-serif">Target</text>
            <path d="M 111 61 C 140 61, 146 61, 175 61" fill="none" stroke="#7da6bd" stroke-width="2"/>
        </svg>`,
        text: "<b>Blue dot (&#9679;)</b> = data. Drag values into inputs. Click any wire to delete it."
    },
    {
        svg: `<svg viewBox="0 0 286 112" xmlns="http://www.w3.org/2000/svg">
            <rect x="12" y="18" width="128" height="74" fill="#232323" stroke="#3e3e3e"/>
            <rect x="12" y="18" width="128" height="18" fill="#243344"/>
            <text x="18" y="30" fill="#eee" font-size="9" font-family="Segoe UI,sans-serif">Spawn Prop</text>
            <rect x="118" y="21" width="17" height="12" fill="#34485c" stroke="#7da6bd"/>
            <circle cx="126.5" cy="27" r="2.2" fill="#fff"/>
            <rect x="20" y="48" width="84" height="15" fill="#141414" stroke="#363636"/>
            <text x="24" y="59" fill="#999" font-size="8" font-family="Consolas,monospace">"models/..."</text>
            <rect x="108" y="48" width="22" height="15" fill="#34485c" stroke="#7da6bd"/>
            <text x="113" y="58" fill="#fff" font-size="8.5" font-family="Consolas,monospace">...</text>
            <path d="M 142 55 L 172 55" stroke="#7da6bd" stroke-width="1.5" stroke-dasharray="3,2"/>
            <rect x="176" y="18" width="98" height="74" fill="#171717" stroke="#444"/>
            <polygon points="225,30 249,42 225,54 201,42" fill="none" stroke="#7da6bd" stroke-width="1.3"/>
            <polygon points="201,42 225,54 225,78 201,66" fill="none" stroke="#5b7c8f" stroke-width="1.2"/>
            <polygon points="249,42 225,54 225,78 249,66" fill="none" stroke="#5b7c8f" stroke-width="1.2"/>
        </svg>`,
        text: "<b>3D Preview:</b> click <b>...</b> to pick &amp; preview CS2 assets, or the <b>eye</b> icon to preview effects."
    }
];

const tutBox = document.getElementById("tutBox");
const tutTitle = document.getElementById("tutTitle");
const tutBody = document.getElementById("tutBody");
const tutNext = document.getElementById("tutNext");
const tutPrev = document.getElementById("tutPrev");
let tutIdx = 0;

function showTut(i = 0) {
    tutIdx = i;
    tutTitle.textContent = `${tutIdx + 1} / ${TUT_STEPS.length}`;
    tutBody.innerHTML = TUT_STEPS[tutIdx].svg + `<div>${TUT_STEPS[tutIdx].text}</div>`;
    tutPrev.style.visibility = tutIdx === 0 ? "hidden" : "visible";
    tutNext.textContent = tutIdx === TUT_STEPS.length - 1 ? "Done" : "Next";
    tutBox.hidden = false;
}

function closeTut() {
    tutBox.hidden = true;
    try { localStorage.setItem("cskript_tut_done", "1"); } catch {}
}

tutPrev.addEventListener("click", () => { if (tutIdx > 0) showTut(tutIdx - 1); });
tutNext.addEventListener("click", () => {
    if (tutIdx < TUT_STEPS.length - 1) showTut(tutIdx + 1);
    else closeTut();
});
document.getElementById("tutSkip").addEventListener("click", closeTut);
document.getElementById("tutClose").addEventListener("click", closeTut);
document.getElementById("btnHelp").addEventListener("click", () => showTut(0));
tutBox.addEventListener("mousedown", e => e.stopPropagation());
tutBox.addEventListener("wheel", e => e.stopPropagation());

updateTransform();
const saved = localStorage.getItem(STORAGE_KEY);
if (saved) {
    try { loadGraph(JSON.parse(saved), true); }
    catch { loadTemplate("lifesteal"); }
} else {
    loadTemplate("lifesteal");
}
if (!localStorage.getItem("cskript_tut_done")) showTut(0);
