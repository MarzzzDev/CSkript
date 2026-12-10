const PLAYER_READ = [
    "slot", "name", "userid", "steamid", "steamid2", "steamid3", "ip", "team", "clan",
    "ping", "score", "mvps", "fov", "kills", "deaths", "assists", "damage dealt", "money",
    "voice flags", "muted", "gagged", "buttons", "alive", "pawn", "controller",
    "active weapon", "weapon count", "health", "max health", "armor", "has helmet",
    "has defuser", "gravity", "speed", "move type", "scoped", "in buyzone", "on ground",
    "in air", "ducking", "frozen", "flash duration", "flash alpha", "origin", "velocity",
    "view offset", "eye position", "eye angles", "rotation", "model", "scale",
    "aim position", "aim entity", "aim target"
];

const PLAYER_WRITE = [
    "health", "max health", "armor", "has helmet", "has defuser", "gravity", "speed",
    "velocity", "money", "team", "fov", "clan", "name", "score", "mvps", "kills",
    "deaths", "assists", "flash duration", "flash alpha", "frozen", "noclip", "godmode",
    "invisible", "alpha", "model", "scale", "origin", "angles", "move type",
    "voice flags", "muted", "no block", "solid"
];

const ENTITY_READ = [
    "designer name", "classname", "handle", "index", "health", "max health", "team",
    "gravity", "move type", "flags", "origin", "velocity", "rotation", "scale", "owner"
];

const KW_RE = /\b(command|on|every|options|function|menu|title|option|if|else|then|stop|return|loop|while|after|start timer|cancel timer|call|with|and|or|not|is not|is|true|false|null)\b/g;
const FN_RE = /\b(set|add|subtract|multiply|divide|delete|clear|sort|shuffle|send chat|send center html|send center alert|send center|send console|broadcast|print|cancel chat|cancel damage|heal|kill|slay|respawn|kick|ban|freeze|unfreeze|noclip|unnoclip|blind|unblind|slap|push|swap|bury|unbury|mute|unmute|gag|ungag|silence|unsilence|teleport|deal|give named item|give money|take money|give armor|strip weapons|remove weapon|remove|drop|equip|refill ammo|spawn particle|spawn light|spawn prop|spawn entity|play sound|draw beam|draw text|trace|color|hide|show|scale|parent|unparent|fire input|explode|shake|fade|precache|grant permission|revoke permission|open menu|open html menu|open console menu|close menu|execute command|terminate round|defuse bomb|pause match|unpause match|change map|save variables|reload scripts)\b/g;

function esc(s) {
    return s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;");
}

function highlight(src) {
    return src.split("\n").map(line => {
        const ci = line.indexOf("#");
        const head = ci >= 0 ? line.slice(0, ci) : line;
        const comment = ci >= 0 ? `<span class="cm">${esc(line.slice(ci))}</span>` : "";

        const strings = [];
        let out = esc(head).replace(/"([^"]*)"/g, m => {
            strings.push(`<span class="str">${m}</span>`);
            return `\x00${strings.length - 1}\x00`;
        });

        out = out
            .replace(/\{[^}]+\}/g, m => `<span class="vr">${m}</span>`)
            .replace(KW_RE, '<span class="kw">$1</span>')
            .replace(FN_RE, '<span class="fn">$1</span>')
            .replace(/\b(\d+(?:\.\d+)?)\b/g, '<span class="num">$1</span>')
            .replace(/\x00(\d+)\x00/g, (_, i) => strings[+i]);

        return out + comment;
    }).join("\n");
}

document.getElementById("propsPlayerRead").textContent = PLAYER_READ.join(", ");
document.getElementById("propsPlayerWrite").textContent = PLAYER_WRITE.join(", ");
document.getElementById("propsEntityRead").textContent = ENTITY_READ.join(", ");

for (const block of document.querySelectorAll(".code-block")) {
    const code = block.querySelector("pre code");
    if (!code) continue;
    const raw = code.textContent;
    const btn = document.createElement("button");
    btn.className = "copy-btn";
    btn.textContent = "copy";
    btn.onclick = () => {
        navigator.clipboard.writeText(raw);
        btn.textContent = "copied";
        setTimeout(() => btn.textContent = "copy", 1200);
    };
    block.appendChild(btn);
    code.innerHTML = highlight(raw);
}

const evData = window.CSK_EVENTS || { gameEvents: [], listeners: [] };
const lBody = document.querySelector("#listenersTable tbody");
for (const l of evData.listeners) {
    const tr = document.createElement("tr");
    tr.innerHTML = `<td><code>${esc(l.name)}:</code></td><td>${esc(l.note || "-")}</td>`;
    lBody.appendChild(tr);
}

const evFilter = document.getElementById("eventFilter");
const evCount = document.getElementById("eventCount");
const evGrid = document.getElementById("eventGrid");

function drawEvents(q) {
    const term = q.trim().toLowerCase();
    const list = term ? evData.gameEvents.filter(e => e.toLowerCase().includes(term)) : evData.gameEvents;
    evCount.textContent = `${list.length} / ${evData.gameEvents.length} events (click to copy)`;
    evGrid.innerHTML = "";
    for (const ev of list) {
        const el = document.createElement("div");
        el.className = "event-item";
        el.textContent = `on ${ev}:`;
        el.onclick = () => {
            navigator.clipboard.writeText(`on ${ev}:\n    `);
            el.textContent = "copied";
            setTimeout(() => el.textContent = `on ${ev}:`, 900);
        };
        evGrid.appendChild(el);
    }
}

drawEvents("");
evFilter.oninput = () => drawEvents(evFilter.value);

const searchInput = document.getElementById("globalSearch");
const searchBox = document.getElementById("searchResults");
const entries = [];

for (const sec of document.querySelectorAll("main section")) {
    const h = sec.querySelector("h1, h2");
    if (h) entries.push({ label: h.textContent, cat: "section", href: "#" + sec.id });
    for (const h3 of sec.querySelectorAll("h3")) {
        entries.push({ label: h3.textContent, cat: h ? h.textContent : "", href: "#" + sec.id });
    }
}
for (const p of [...PLAYER_READ, ...PLAYER_WRITE, ...ENTITY_READ]) {
    entries.push({ label: p, cat: "property", href: "#properties" });
}
for (const l of evData.listeners) {
    entries.push({ label: l.name, cat: "listener", href: "#events" });
}
for (const ev of evData.gameEvents) {
    entries.push({ label: `on ${ev}`, cat: "event", href: "#events", ev });
}

searchInput.oninput = () => {
    const q = searchInput.value.trim().toLowerCase();
    if (!q) { searchBox.classList.add("hidden"); return; }
    const hits = entries.filter(x => x.label.toLowerCase().includes(q)).slice(0, 18);
    searchBox.innerHTML = "";
    if (!hits.length) {
        searchBox.innerHTML = `<div class="sr-item"><span>no matches</span></div>`;
    } else {
        for (const h of hits) {
            const a = document.createElement("a");
            a.className = "sr-item";
            a.href = h.href;
            a.innerHTML = `<span>${esc(h.label)}</span><span class="sr-cat">${esc(h.cat)}</span>`;
            a.onclick = () => {
                searchBox.classList.add("hidden");
                if (h.ev) { evFilter.value = h.ev; drawEvents(h.ev); }
            };
            searchBox.appendChild(a);
        }
    }
    searchBox.classList.remove("hidden");
};

document.addEventListener("click", e => {
    if (!e.target.closest(".search-wrap")) searchBox.classList.add("hidden");
});

document.addEventListener("keydown", e => {
    if ((e.ctrlKey && e.key.toLowerCase() === "k") || (e.key === "/" && document.activeElement.tagName !== "INPUT")) {
        e.preventDefault();
        searchInput.focus();
        searchInput.select();
    } else if (e.key === "Escape") {
        searchBox.classList.add("hidden");
        searchInput.blur();
    }
});

const sideLinks = [...document.querySelectorAll(".side-link")];
const sections = sideLinks.map(l => document.querySelector(l.getAttribute("href"))).filter(Boolean);

function syncNav() {
    let cur = sections[0];
    for (const s of sections) {
        if (s.getBoundingClientRect().top <= 110) cur = s;
    }
    for (const l of sideLinks) {
        l.classList.toggle("active", cur && l.getAttribute("href") === "#" + cur.id);
    }
}

window.addEventListener("scroll", syncNav, { passive: true });
syncNav();
