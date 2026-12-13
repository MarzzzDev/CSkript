const GAME_EVENTS = window.CSK_EVENTS?.gameEvents || ["player spawn", "player death", "player hurt", "bullet impact", "round start", "round end"];
const ENGINE_LISTENERS = [
    ...(window.CSK_EVENTS?.listeners || []).map(l => l.name),
    "on player audio",
    "on custom hud clicked",
    "on load",
    "on unload",
    "every tick"
];

const PROPS = [
    "health", "max health", "armor", "money", "gravity", "speed", "fov", "clan",
    "name", "steamid", "team", "slot", "userid", "kills", "deaths", "score",
    "origin", "velocity", "eye position", "eye angles", "aim position", "aim target",
    "rotation", "active weapon", "designer name", "model", "scale", "move type",
    "pawn", "controller", "handle", "clip", "reserve", "weapon damage",
    "x", "y", "z", "pitch", "yaw", "roll", "count"
];

const NODE_DEFS = {
    event_game: {
        cat: "Triggers", title: "On Game Event", kind: "event",
        fields: [
            { id: "phase", type: "select", options: ["on", "on pre"], def: "on" },
            { id: "event", type: "select", options: GAME_EVENTS, def: "bullet impact" }
        ],
        ins: [],
        outs: [
            { id: "exec", type: "exec", label: "" },
            { id: "player", type: "data", label: "player", expr: "player" },
            { id: "attacker", type: "data", label: "attacker", expr: "attacker" },
            { id: "victim", type: "data", label: "victim", expr: "victim" },
            { id: "x", type: "data", label: "x", expr: "x" },
            { id: "y", type: "data", label: "y", expr: "y" },
            { id: "z", type: "data", label: "z", expr: "z" }
        ],
        header: (f) => `${f.phase} ${f.event}:`
    },
    event_listener: {
        cat: "Triggers", title: "On Listener", kind: "event",
        fields: [{ id: "listener", type: "select", options: ENGINE_LISTENERS, def: "on load" }],
        ins: [],
        outs: [
            { id: "exec", type: "exec", label: "" },
            { id: "player", type: "data", label: "player", expr: "player" },
            { id: "entity", type: "data", label: "entity", expr: "entity" },
            { id: "ent1", type: "data", label: "entity 1", expr: "entity 1" },
            { id: "ent2", type: "data", label: "entity 2", expr: "entity 2" },
            { id: "map", type: "data", label: "map name", expr: "map name" }
        ],
        header: (f) => `${f.listener}:`
    },
    event_command: {
        cat: "Triggers", title: "Command", kind: "event",
        fields: [
            { id: "name", type: "text", def: "test", label: "cmd" },
            { id: "aliases", type: "text", def: "", label: "aliases" }
        ],
        ins: [],
        outs: [
            { id: "exec", type: "exec", label: "" },
            { id: "sender", type: "data", label: "sender", expr: "sender" },
            { id: "arg1", type: "data", label: "arg 1", expr: "arg 1" },
            { id: "argstr", type: "data", label: "arg-string", expr: "arg-string" },
            { id: "argcnt", type: "data", label: "arg-count", expr: "arg-count" }
        ],
        header: (f) => {
            const al = (f.aliases || "").split(",").map(s => s.trim()).filter(Boolean);
            return `command "${f.name || "cmd"}"${al.length ? ` with aliases ${al.map(a => `"${a}"`).join(", ")}` : ""}:`;
        }
    },
    event_every: {
        cat: "Triggers", title: "Every N Seconds", kind: "event",
        fields: [{ id: "sec", type: "text", def: "1", label: "sec" }],
        ins: [],
        outs: [{ id: "exec", type: "exec", label: "" }],
        header: (f) => `every ${f.sec || "1"} seconds:`
    },
    event_function: {
        cat: "Triggers", title: "Function", kind: "event",
        fields: [{ id: "name", type: "text", def: "my_func", label: "name" }],
        ins: [],
        outs: [
            { id: "exec", type: "exec", label: "" },
            { id: "arg1", type: "data", label: "arg 1", expr: "arg 1" },
            { id: "arg2", type: "data", label: "arg 2", expr: "arg 2" }
        ],
        header: (f) => `function "${f.name || "my_func"}":`
    },
    event_on_cmd: {
        cat: "Triggers", title: "On Command", kind: "event",
        fields: [{ id: "cmd", type: "text", def: "say", label: "cmd" }],
        ins: [],
        outs: [
            { id: "exec", type: "exec", label: "" },
            { id: "player", type: "data", label: "player", expr: "player" }
        ],
        header: (f) => `on command "${f.cmd || "say"}":`
    },
    event_custom: {
        cat: "Triggers", title: "On Custom Event", kind: "event",
        fields: [{ id: "name", type: "text", def: "my_event", label: "name" }],
        ins: [],
        outs: [
            { id: "exec", type: "exec", label: "" },
            { id: "arg1", type: "data", label: "arg 1", expr: "arg 1" }
        ],
        header: (f) => `on custom event "${f.name || "my_event"}":`
    },
    event_output: {
        cat: "Triggers", title: "On Entity Output", kind: "event",
        fields: [
            { id: "out", type: "text", def: "OnPressed", label: "output" },
            { id: "cls", type: "text", def: "func_button", label: "class" }
        ],
        ins: [],
        outs: [
            { id: "exec", type: "exec", label: "" },
            { id: "entity", type: "data", label: "entity", expr: "entity" }
        ],
        header: (f) => `on entity output "${f.out || "OnPressed"}" of "${f.cls || "func_button"}":`
    },

    flow_branch: {
        cat: "Flow", title: "Branch (If)", kind: "flow",
        ins: [
            { id: "exec", type: "exec", label: "" },
            { id: "cond", type: "data", label: "Condition", def: "true" }
        ],
        outs: [
            { id: "true", type: "exec", label: "True" },
            { id: "false", type: "exec", label: "False" },
            { id: "next", type: "exec", label: "After" }
        ],
        emit: (g, n, ind) => {
            let out = `${ind}if ${g.val(n, "cond", "true")}:\n${g.chain(n, "true", ind + "    ") || ind + "    stop\n"}`;
            const fls = g.chain(n, "false", ind + "    ");
            if (fls) out += `${ind}else:\n${fls}`;
            return out + g.chain(n, "next", ind);
        }
    },
    flow_loop_players: {
        cat: "Flow", title: "ForEach Player", kind: "flow",
        fields: [{ id: "scope", type: "select", options: ["players", "alive players", "dead players", "terrorists", "counter-terrorists", "humans", "bots"], def: "players" }],
        ins: [{ id: "exec", type: "exec", label: "" }],
        outs: [
            { id: "body", type: "exec", label: "Loop Body" },
            { id: "lp", type: "data", label: "loop-player", expr: "loop-player" },
            { id: "done", type: "exec", label: "Completed" }
        ],
        emit: (g, n, ind) => `${ind}loop all ${n.fields.scope}:\n${g.chain(n, "body", ind + "    ") || ind + "    continue\n"}${g.chain(n, "done", ind)}`
    },
    flow_loop_times: {
        cat: "Flow", title: "Loop N Times", kind: "flow",
        ins: [
            { id: "exec", type: "exec", label: "" },
            { id: "count", type: "data", label: "Count", def: "5" }
        ],
        outs: [
            { id: "body", type: "exec", label: "Loop Body" },
            { id: "num", type: "data", label: "loop-number", expr: "loop-number" },
            { id: "done", type: "exec", label: "Completed" }
        ],
        emit: (g, n, ind) => `${ind}loop ${g.val(n, "count", "5")} times:\n${g.chain(n, "body", ind + "    ") || ind + "    continue\n"}${g.chain(n, "done", ind)}`
    },
    flow_loop_list: {
        cat: "Flow", title: "ForEach In List", kind: "flow",
        ins: [
            { id: "exec", type: "exec", label: "" },
            { id: "list", type: "data", label: "List", def: "{-list}" }
        ],
        outs: [
            { id: "body", type: "exec", label: "Loop Body" },
            { id: "val", type: "data", label: "loop-value", expr: "loop-value" },
            { id: "idx", type: "data", label: "loop-index", expr: "loop-index" },
            { id: "done", type: "exec", label: "Completed" }
        ],
        emit: (g, n, ind) => `${ind}loop ${g.val(n, "list", "{-list}")}:\n${g.chain(n, "body", ind + "    ") || ind + "    continue\n"}${g.chain(n, "done", ind)}`
    },
    flow_delay: {
        cat: "Flow", title: "Delay (After)", kind: "flow",
        ins: [
            { id: "exec", type: "exec", label: "" },
            { id: "sec", type: "data", label: "Seconds", def: "1" }
        ],
        outs: [
            { id: "body", type: "exec", label: "Delayed" },
            { id: "next", type: "exec", label: "Immediately" }
        ],
        emit: (g, n, ind) => `${ind}after ${g.val(n, "sec", "1")} seconds:\n${g.chain(n, "body", ind + "    ") || ind + "    stop\n"}${g.chain(n, "next", ind)}`
    },
    flow_next_frame: {
        cat: "Flow", title: "Next Frame", kind: "flow",
        ins: [{ id: "exec", type: "exec", label: "" }],
        outs: [{ id: "body", type: "exec", label: "Next Frame" }, { id: "next", type: "exec", label: "Now" }],
        emit: (g, n, ind) => `${ind}on next frame:\n${g.chain(n, "body", ind + "    ") || ind + "    stop\n"}${g.chain(n, "next", ind)}`
    },
    flow_ctrl: {
        cat: "Flow", title: "Stop / Cancel", kind: "flow",
        fields: [{ id: "kind", type: "select", options: ["stop", "break", "continue", "cancel event", "cancel damage", "cancel chat", "cancel command", "dont broadcast"], def: "stop" }],
        ins: [{ id: "exec", type: "exec", label: "" }],
        outs: [],
        emit: (g, n, ind) => `${ind}${n.fields.kind}\n`
    },
    flow_return: {
        cat: "Flow", title: "Return", kind: "flow",
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "val", type: "data", label: "Value", def: "true" }],
        outs: [],
        emit: (g, n, ind) => `${ind}return ${g.val(n, "val", "true")}\n`
    },
    flow_call: {
        cat: "Flow", title: "Call Function", kind: "flow",
        fields: [{ id: "fn", type: "text", def: "my_func", label: "fn" }],
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "args", type: "data", label: "Args", def: "" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => {
            const a = g.val(n, "args", "");
            return a ? `call "${n.fields.fn}" with ${a}` : `call "${n.fields.fn}"`;
        }
    },

    act_teleport: {
        cat: "Player", title: "Teleport", kind: "act", eye: true,
        ins: [
            { id: "exec", type: "exec", label: "" },
            { id: "target", type: "data", label: "Target", def: "player" },
            { id: "pos", type: "data", label: "Position", def: "vector(0, 0, 0)" },
            { id: "ang", type: "data", label: "Angles", def: "" },
            { id: "vel", type: "data", label: "Velocity", def: "" }
        ],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => {
            let s = `teleport ${g.val(n, "target", "player")} to ${g.val(n, "pos", "vector(0, 0, 0)")}`;
            const ang = g.val(n, "ang", ""), vel = g.val(n, "vel", "");
            if (ang) s += ` with angles ${ang}`;
            if (vel) s += (ang ? ` and velocity ${vel}` : ` with velocity ${vel}`);
            return s;
        }
    },
    act_set_prop: {
        cat: "Player", title: "Set Property", kind: "act", eye: true,
        fields: [{ id: "prop", type: "select", options: PROPS, def: "health" }],
        ins: [
            { id: "exec", type: "exec", label: "" },
            { id: "target", type: "data", label: "Target", def: "player" },
            { id: "val", type: "data", label: "Value", def: "100", asset: "players" }
        ],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `set ${g.val(n, "target", "player")}'s ${n.fields.prop} to ${g.val(n, "val", "100")}`
    },
    act_player: {
        cat: "Player", title: "Player Action", kind: "act",
        fields: [{ id: "act", type: "select", options: ["kill", "commit suicide", "respawn", "freeze", "unfreeze", "noclip", "unnoclip", "blind", "unblind", "bury", "unbury", "mute", "unmute", "gag", "ungag", "silence", "unsilence", "kick"], def: "kill" }],
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "target", type: "data", label: "Target", def: "player" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `${n.fields.act} ${g.val(n, "target", "player")}`
    },
    act_damage: {
        cat: "Player", title: "Deal Damage", kind: "act",
        ins: [
            { id: "exec", type: "exec", label: "" },
            { id: "dmg", type: "data", label: "Damage", def: "25" },
            { id: "victim", type: "data", label: "Victim", def: "player" },
            { id: "atk", type: "data", label: "Attacker", def: "attacker" }
        ],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `deal ${g.val(n, "dmg", "25")} damage to ${g.val(n, "victim", "player")} from ${g.val(n, "atk", "attacker")}`
    },
    act_heal_slap: {
        cat: "Player", title: "Heal / Slap", kind: "act",
        fields: [{ id: "act", type: "select", options: ["heal", "slap"], def: "heal" }],
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "target", type: "data", label: "Target", def: "player" }, { id: "amt", type: "data", label: "Amount", def: "25" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `${n.fields.act} ${g.val(n, "target", "player")} by ${g.val(n, "amt", "25")}`
    },
    act_push: {
        cat: "Player", title: "Push", kind: "act",
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "target", type: "data", label: "Target", def: "player" }, { id: "vec", type: "data", label: "Vector", def: "vector(0, 0, 300)" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `push ${g.val(n, "target", "player")} with ${g.val(n, "vec", "vector(0, 0, 300)")}`
    },
    act_team: {
        cat: "Player", title: "Switch Team", kind: "act",
        fields: [{ id: "team", type: "select", options: ["2", "3", "1"], def: "2" }],
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "target", type: "data", label: "Target", def: "player" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `switch ${g.val(n, "target", "player")} to team ${n.fields.team}`
    },
    act_cooldown: {
        cat: "Player", title: "Set Cooldown", kind: "act",
        fields: [{ id: "name", type: "text", def: "ability", label: "name" }],
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "target", type: "data", label: "Target", def: "sender" }, { id: "sec", type: "data", label: "Sec", def: "10" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `set cooldown "${n.fields.name}" of ${g.val(n, "target", "sender")} to ${g.val(n, "sec", "10")} seconds`
    },

    act_give: {
        cat: "Weapons", title: "Give Weapon", kind: "act", eye: true,
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "item", type: "data", label: "Item", def: '"weapon_ak47"', asset: "weapons" }, { id: "target", type: "data", label: "Target", def: "player" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `give named item ${g.val(n, "item", '"weapon_ak47"')} to ${g.val(n, "target", "player")}`
    },
    act_strip: {
        cat: "Weapons", title: "Weapon Action", kind: "act",
        fields: [{ id: "act", type: "select", options: ["strip weapons from", "drop active weapon of", "drop all weapons of", "refill ammo of"], def: "strip weapons from" }],
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "target", type: "data", label: "Target", def: "player" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `${n.fields.act} ${g.val(n, "target", "player")}`
    },

    act_glow: {
        cat: "Visuals & World", title: "Glow", kind: "act", eye: true,
        ins: [
            { id: "exec", type: "exec", label: "" },
            { id: "target", type: "data", label: "Target", def: "player" },
            { id: "r", type: "data", label: "R", def: "255" },
            { id: "g", type: "data", label: "G", def: "0" },
            { id: "b", type: "data", label: "B", def: "0" },
            { id: "viewer", type: "data", label: "For", def: "enemies" }
        ],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `glow ${g.val(n, "target", "player")} color ${g.val(n, "r", "255")} ${g.val(n, "g", "0")} ${g.val(n, "b", "0")} for ${g.val(n, "viewer", "enemies")}`
    },
    act_color: {
        cat: "Visuals & World", title: "Color / Alpha", kind: "act", eye: true,
        ins: [
            { id: "exec", type: "exec", label: "" },
            { id: "target", type: "data", label: "Target", def: "player" },
            { id: "r", type: "data", label: "R", def: "255" },
            { id: "g", type: "data", label: "G", def: "255" },
            { id: "b", type: "data", label: "B", def: "255" },
            { id: "a", type: "data", label: "A", def: "255" }
        ],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `color ${g.val(n, "target", "player")} ${g.val(n, "r", "255")} ${g.val(n, "g", "255")} ${g.val(n, "b", "255")} ${g.val(n, "a", "255")}`
    },
    act_scale: {
        cat: "Visuals & World", title: "Scale", kind: "act", eye: true,
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "target", type: "data", label: "Target", def: "player" }, { id: "val", type: "data", label: "Scale", def: "1.5" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `scale ${g.val(n, "target", "player")} to ${g.val(n, "val", "1")}`
    },
    act_unglow: {
        cat: "Visuals & World", title: "Unglow", kind: "act",
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "target", type: "data", label: "Target", def: "player" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `unglow ${g.val(n, "target", "player")}`
    },
    act_vis: {
        cat: "Visuals & World", title: "Hide / Show", kind: "act", eye: true,
        fields: [{ id: "act", type: "select", options: ["hide", "show"], def: "hide" }, { id: "scope", type: "select", options: ["all", "enemies", "teammates"], def: "enemies" }],
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "target", type: "data", label: "Target", def: "player" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `${n.fields.act} ${g.val(n, "target", "player")} ${n.fields.act === "hide" ? "from" : "to"} ${n.fields.scope}`
    },
    act_spawn: {
        cat: "Visuals & World", title: "Spawn Prop / Entity", kind: "act", eye: true,
        fields: [{ id: "kind", type: "select", options: ["prop", "entity", "particle"], def: "prop" }],
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "path", type: "data", label: "Path", def: '"models/props/de_nuke/hr_nuke/chainlink_fence_001/chainlink_fence_001_128_capped.vmdl"', asset: "models" }, { id: "pos", type: "data", label: "Pos", def: "player's aim position" }],
        outs: [{ id: "exec", type: "exec", label: "" }, { id: "ent", type: "data", label: "last spawned", expr: "last spawned" }],
        stmt: (g, n) => `spawn ${n.fields.kind} ${g.val(n, "path", '"models/..."')} at ${g.val(n, "pos", "player's aim position")}`
    },
    act_explode: {
        cat: "Visuals & World", title: "Explode", kind: "act",
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "pos", type: "data", label: "Pos", def: "player's aim position" }, { id: "dmg", type: "data", label: "Damage", def: "100" }, { id: "rad", type: "data", label: "Radius", def: "250" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `explode at ${g.val(n, "pos", "player's aim position")} with damage ${g.val(n, "dmg", "100")} and radius ${g.val(n, "rad", "250")}`
    },
    act_sound: {
        cat: "Visuals & World", title: "Play Sound", kind: "act",
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "snd", type: "data", label: "Sound", def: '"sounds/weapons/c4/c4_draw.vsnd"' }, { id: "target", type: "data", label: "Target", def: "player" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `play sound ${g.val(n, "snd", '"sounds/..."')} to ${g.val(n, "target", "player")}`
    },
    act_input: {
        cat: "Visuals & World", title: "Fire Input", kind: "act",
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "inp", type: "data", label: "Input", def: '"Kill"' }, { id: "val", type: "data", label: "Value", def: "" }, { id: "ent", type: "data", label: "Entity", def: "last spawned" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => {
            const v = g.val(n, "val", "");
            return v ? `fire input ${g.val(n, "inp", '"TurnOff"')} with ${v} on ${g.val(n, "ent", "last spawned")}` : `fire input ${g.val(n, "inp", '"Kill"')} on ${g.val(n, "ent", "last spawned")}`;
        }
    },
    act_precache: {
        cat: "Visuals & World", title: "Precache", kind: "act", eye: true,
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "path", type: "data", label: "Path", def: '"models/..."', asset: "models" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `precache ${g.val(n, "path", '"models/..."')}`
    },
    act_exec: {
        cat: "Server", title: "Execute Command", kind: "act",
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "cmd", type: "data", label: "Cmd", def: '"mp_restartgame 1"' }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `execute command ${g.val(n, "cmd", '"mp_restartgame 1"')}`
    },

    act_send: {
        cat: "Chat & Menus", title: "Send Message", kind: "act",
        fields: [{ id: "mode", type: "select", options: ["chat", "center", "center html", "center alert", "console"], def: "chat" }],
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "msg", type: "data", label: "Text", def: '"hello"' }, { id: "target", type: "data", label: "Target", def: "player" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `send ${n.fields.mode} ${g.val(n, "msg", '"hello"')} to ${g.val(n, "target", "player")}`
    },
    act_broadcast: {
        cat: "Chat & Menus", title: "Broadcast", kind: "act",
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "msg", type: "data", label: "Text", def: '"hello"' }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `broadcast ${g.val(n, "msg", '"hello"')}`
    },
    act_print: {
        cat: "Chat & Menus", title: "Print Console", kind: "act",
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "msg", type: "data", label: "Text", def: '"debug"' }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `print ${g.val(n, "msg", '"debug"')}`
    },
    act_create_menu: {
        cat: "Chat & Menus", title: "Create Menu", kind: "act",
        fields: [{ id: "name", type: "text", def: "my_menu", label: "id" }],
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "title", type: "data", label: "Title", def: '"Menu"' }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `create menu "${n.fields.name}" titled ${g.val(n, "title", '"Menu"')}`
    },
    act_add_opt: {
        cat: "Chat & Menus", title: "Add Menu Option", kind: "act",
        fields: [{ id: "menu", type: "text", def: "my_menu", label: "menu" }, { id: "fn", type: "text", def: "on_pick", label: "fn" }],
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "label", type: "data", label: "Label", def: '"Option"' }, { id: "args", type: "data", label: "Args", def: "" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => {
            const a = g.val(n, "args", "");
            return `add option ${g.val(n, "label", '"Option"')} to menu "${n.fields.menu}" running "${n.fields.fn}"${a ? ` with ${a}` : ""}`;
        }
    },
    act_open_menu: {
        cat: "Chat & Menus", title: "Open Menu", kind: "act",
        fields: [{ id: "mode", type: "select", options: ["html", "chat", "console"], def: "html" }, { id: "name", type: "text", def: "my_menu", label: "id" }],
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "target", type: "data", label: "Target", def: "sender" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `open ${n.fields.mode} menu "${n.fields.name}" for ${g.val(n, "target", "sender")}`
    },

    act_set_var: {
        cat: "Variables", title: "Set Variable", kind: "act",
        fields: [{ id: "var", type: "text", def: "{_x}", label: "var" }],
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "val", type: "data", label: "Value", def: "0" }],
        outs: [{ id: "exec", type: "exec", label: "" }, { id: "out", type: "data", label: "Val", expr: (n) => n.fields.var }],
        stmt: (g, n) => `set ${n.fields.var} to ${g.val(n, "val", "0")}`
    },
    act_set_pvar: {
        cat: "Variables", title: "Set Player Var", kind: "act",
        fields: [{ id: "name", type: "text", def: "prevammo", label: "name" }],
        ins: [
            { id: "exec", type: "exec", label: "" },
            { id: "player", type: "data", label: "Player", def: "player" },
            { id: "val", type: "data", label: "Value", def: "0" }
        ],
        outs: [
            { id: "exec", type: "exec", label: "" },
            { id: "out", type: "data", label: "Val", eval: (g, n) => `{-${n.fields.name || "var"}::%${g.val(n, "player", "player")}'s slot%}` }
        ],
        stmt: (g, n) => `set {-${n.fields.name || "var"}::%${g.val(n, "player", "player")}'s slot%} to ${g.val(n, "val", "0")}`
    },
    act_mod_var: {
        cat: "Variables", title: "Add / Subtract Var", kind: "act",
        fields: [{ id: "op", type: "select", options: ["add", "subtract"], def: "add" }, { id: "var", type: "text", def: "{_x}", label: "var" }],
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "val", type: "data", label: "Amount", def: "1" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `${n.fields.op} ${g.val(n, "val", "1")} ${n.fields.op === "add" ? "to" : "from"} ${n.fields.var}`
    },
    act_save_json: {
        cat: "Variables", title: "Save JSON", kind: "act",
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "val", type: "data", label: "Data", def: "{-data}" }, { id: "name", type: "data", label: "Name", def: '"data"' }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `save json ${g.val(n, "val", "{-data}")} to ${g.val(n, "name", '"data"')}`
    },
    act_raw: {
        cat: "Flow", title: "Raw Statement", kind: "act",
        fields: [{ id: "code", type: "text", def: "set damage to damage * 2", label: "line" }],
        ins: [{ id: "exec", type: "exec", label: "" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => n.fields.code || "stop"
    },

    pure_vec: {
        cat: "Math & Vectors", title: "Make Vector", kind: "pure",
        ins: [{ id: "x", type: "data", label: "X", def: "0" }, { id: "y", type: "data", label: "Y", def: "0" }, { id: "z", type: "data", label: "Z", def: "0" }],
        outs: [{ id: "out", type: "data", label: "Vector", eval: (g, n) => `vector(${g.val(n, "x", "0")}, ${g.val(n, "y", "0")}, ${g.val(n, "z", "0")})` }]
    },
    pure_ang: {
        cat: "Math & Vectors", title: "Make Angle", kind: "pure", eye: true,
        ins: [{ id: "p", type: "data", label: "Pitch", def: "0" }, { id: "y", type: "data", label: "Yaw", def: "0" }, { id: "r", type: "data", label: "Roll", def: "0" }],
        outs: [{ id: "out", type: "data", label: "Angle", eval: (g, n) => `angle(${g.val(n, "p", "0")}, ${g.val(n, "y", "0")}, ${g.val(n, "r", "0")})` }]
    },
    pure_vec_ang: {
        cat: "Math & Vectors", title: "Vector To Angles", kind: "pure",
        ins: [{ id: "vec", type: "data", label: "Dir", def: "vector(1, 0, 0)" }],
        outs: [
            { id: "pitch", type: "data", label: "Pitch", eval: (g, n) => `deg(atan2(-(${g.val(n, "vec", "vector(1, 0, 0)")}'s z), sqrt((${g.val(n, "vec", "vector(1, 0, 0)")}'s x) * (${g.val(n, "vec", "vector(1, 0, 0)")}'s x) + (${g.val(n, "vec", "vector(1, 0, 0)")}'s y) * (${g.val(n, "vec", "vector(1, 0, 0)")}'s y)))` },
            { id: "yaw", type: "data", label: "Yaw", eval: (g, n) => `deg(atan2(${g.val(n, "vec", "vector(1, 0, 0)")}'s y, ${g.val(n, "vec", "vector(1, 0, 0)")}'s x))` }
        ]
    },
    pure_math: {
        cat: "Math & Vectors", title: "Math", kind: "pure",
        fields: [{ id: "op", type: "select", options: ["+", "-", "*", "/", "%"], def: "+" }],
        ins: [{ id: "a", type: "data", label: "A", def: "0" }, { id: "b", type: "data", label: "B", def: "5" }],
        outs: [{ id: "out", type: "data", label: "Result", eval: (g, n) => `(${g.val(n, "a", "0")} ${n.fields.op} ${g.val(n, "b", "0")})` }]
    },
    pure_clamp: {
        cat: "Math & Vectors", title: "Clamp", kind: "pure",
        ins: [{ id: "v", type: "data", label: "Val", def: "0" }, { id: "min", type: "data", label: "Min", def: "0" }, { id: "max", type: "data", label: "Max", def: "100" }],
        outs: [{ id: "out", type: "data", label: "Result", eval: (g, n) => `clamp(${g.val(n, "v", "0")}, ${g.val(n, "min", "0")}, ${g.val(n, "max", "100")})` }]
    },
    pure_random: {
        cat: "Math & Vectors", title: "Random", kind: "pure",
        fields: [{ id: "kind", type: "select", options: ["integer", "number"], def: "integer" }],
        ins: [{ id: "a", type: "data", label: "Min", def: "1" }, { id: "b", type: "data", label: "Max", def: "10" }],
        outs: [{ id: "out", type: "data", label: "Value", eval: (g, n) => `random ${n.fields.kind} between ${g.val(n, "a", "1")} and ${g.val(n, "b", "10")}` }]
    },
    pure_dist: {
        cat: "Math & Vectors", title: "Distance", kind: "pure",
        ins: [{ id: "a", type: "data", label: "A", def: "player's origin" }, { id: "b", type: "data", label: "B", def: "attacker's origin" }],
        outs: [{ id: "out", type: "data", label: "Dist", eval: (g, n) => `distance between ${g.val(n, "a", "player's origin")} and ${g.val(n, "b", "attacker's origin")}` }]
    },
    pure_prop: {
        cat: "Values", title: "Get Property", kind: "pure",
        fields: [{ id: "prop", type: "select", options: PROPS, def: "health" }],
        ins: [{ id: "target", type: "data", label: "Target", def: "player" }],
        outs: [{ id: "out", type: "data", label: "Value", eval: (g, n) => `${g.val(n, "target", "player")}'s ${n.fields.prop}` }]
    },
    pure_event_field: {
        cat: "Values", title: "Event Field", kind: "pure",
        fields: [{ id: "key", type: "text", def: "weapon", label: "field" }],
        ins: [],
        outs: [{ id: "out", type: "data", label: "Value", eval: (g, n) => n.fields.key || "x" }]
    },
    pure_var: {
        cat: "Variables", title: "Get Variable", kind: "pure",
        fields: [{ id: "var", type: "text", def: "{_x}", label: "var" }],
        ins: [],
        outs: [{ id: "out", type: "data", label: "Value", eval: (g, n) => n.fields.var || "{_x}" }]
    },
    pure_pvar: {
        cat: "Variables", title: "Get Player Var", kind: "pure",
        fields: [{ id: "name", type: "text", def: "prevammo", label: "name" }],
        ins: [{ id: "player", type: "data", label: "Player", def: "player" }],
        outs: [{ id: "out", type: "data", label: "Value", eval: (g, n) => `{-${n.fields.name || "var"}::%${g.val(n, "player", "player")}'s slot%}` }]
    },
    pure_load_json: {
        cat: "Variables", title: "Load JSON", kind: "pure",
        ins: [{ id: "name", type: "data", label: "Name", def: '"data"' }],
        outs: [{ id: "out", type: "data", label: "Data", eval: (g, n) => `load json ${g.val(n, "name", '"data"')}` }]
    },
    pure_compare: {
        cat: "Logic", title: "Compare", kind: "pure",
        fields: [{ id: "op", type: "select", options: ["=", "!=", "<", ">", "<=", ">=", "contains"], def: "=" }],
        ins: [{ id: "a", type: "data", label: "A", def: "0" }, { id: "b", type: "data", label: "B", def: "0" }],
        outs: [{ id: "out", type: "data", label: "Bool", eval: (g, n) => `${g.val(n, "a", "0")} ${n.fields.op} ${g.val(n, "b", "0")}` }]
    },
    pure_pred: {
        cat: "Logic", title: "Check State", kind: "pure",
        fields: [{ id: "pred", type: "select", options: ["is valid", "is not valid", "is alive", "is dead", "is on ground", "is in air", "is a bot", "is glowing", "is hidden", "is set", "is not set", "is empty", "is not empty", "is a number"], def: "is valid" }],
        ins: [{ id: "subj", type: "data", label: "Target", def: "player" }],
        outs: [{ id: "out", type: "data", label: "Bool", eval: (g, n) => `${g.val(n, "subj", "player")} ${n.fields.pred}` }]
    },
    pure_logic: {
        cat: "Logic", title: "And / Or", kind: "pure",
        fields: [{ id: "op", type: "select", options: ["and", "or"], def: "and" }],
        ins: [{ id: "a", type: "data", label: "A", def: "true" }, { id: "b", type: "data", label: "B", def: "true" }],
        outs: [{ id: "out", type: "data", label: "Bool", eval: (g, n) => `(${g.val(n, "a", "true")} ${n.fields.op} ${g.val(n, "b", "true")})` }]
    },
    pure_not: {
        cat: "Logic", title: "Not", kind: "pure",
        ins: [{ id: "a", type: "data", label: "Bool", def: "true" }],
        outs: [{ id: "out", type: "data", label: "Result", eval: (g, n) => `not ${g.val(n, "a", "true")}` }]
    },
    pure_perm: {
        cat: "Logic", title: "Has Permission", kind: "pure",
        ins: [{ id: "subj", type: "data", label: "Player", def: "sender" }, { id: "perm", type: "data", label: "Flag", def: '"@css/generic"' }],
        outs: [{ id: "out", type: "data", label: "Bool", eval: (g, n) => `${g.val(n, "subj", "sender")} has permission ${g.val(n, "perm", '"@css/generic"')}` }]
    },
    pure_cd: {
        cat: "Logic", title: "Cooldown Active", kind: "pure",
        fields: [{ id: "name", type: "text", def: "ability", label: "name" }],
        ins: [{ id: "target", type: "data", label: "Player", def: "sender" }],
        outs: [{ id: "out", type: "data", label: "Bool", eval: (g, n) => `cooldown "${n.fields.name}" of ${g.val(n, "target", "sender")} is active` }]
    },
    act_create_ent: {
        cat: "Visuals & World", title: "Create Entity", kind: "act",
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "cls", type: "data", label: "Class", def: '"prop_dynamic_override"' }],
        outs: [{ id: "exec", type: "exec", label: "" }, { id: "ent", type: "data", label: "entity", expr: "last spawned" }],
        stmt: (g, n) => `set {_ent} to create entity ${g.val(n, "cls", '"prop_dynamic_override"')}`
    },
    act_dispatch_spawn: {
        cat: "Visuals & World", title: "Dispatch Spawn", kind: "act",
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "ent", type: "data", label: "Entity", def: "{_ent}" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `dispatch spawn ${g.val(n, "ent", "{_ent}")}`
    },
    act_remove_ent: {
        cat: "Visuals & World", title: "Remove Entity", kind: "act",
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "ent", type: "data", label: "Entity", def: "last spawned" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `remove ${g.val(n, "ent", "last spawned")}`
    },
    act_del_var: {
        cat: "Variables", title: "Delete Variable", kind: "act",
        fields: [{ id: "var", type: "text", def: "{_x}", label: "var" }],
        ins: [{ id: "exec", type: "exec", label: "" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `delete ${n.fields.var || "{_x}"}`
    },
    act_set_key: {
        cat: "Variables", title: "Set Map Key", kind: "act",
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "map", type: "data", label: "Map", def: "{_m}" }, { id: "key", type: "data", label: "Key", def: '"k"' }, { id: "val", type: "data", label: "Value", def: "1" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `set key ${g.val(n, "key", '"k"')} of ${g.val(n, "map", "{_m}")} to ${g.val(n, "val", "1")}`
    },
    pure_new_col: {
        cat: "Variables", title: "New Map / List", kind: "pure",
        fields: [{ id: "kind", type: "select", options: ["new map", "new list"], def: "new map" }],
        ins: [],
        outs: [{ id: "out", type: "data", label: "Collection", eval: (g, n) => n.fields.kind }]
    },
    pure_get_key: {
        cat: "Variables", title: "Get Key / Index", kind: "pure",
        ins: [{ id: "col", type: "data", label: "Col", def: "{_m}" }, { id: "key", type: "data", label: "Key", def: '"k"' }],
        outs: [{ id: "out", type: "data", label: "Value", eval: (g, n) => `get(${g.val(n, "col", "{_m}")}, ${g.val(n, "key", '"k"')})` }]
    },
    pure_size: {
        cat: "Variables", title: "Size / Length", kind: "pure",
        ins: [{ id: "val", type: "data", label: "Target", def: "{_list}" }],
        outs: [{ id: "out", type: "data", label: "Count", eval: (g, n) => `length of ${g.val(n, "val", "{_list}")}` }]
    },
    act_hud_layout: {
        cat: "Panorama HUD", title: "Create HUD Layout", kind: "act",
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "path", type: "data", label: "Layout", def: '"panorama/layout/custom_game/hud.vxml_c"' }],
        outs: [{ id: "exec", type: "exec", label: "" }, { id: "ent", type: "data", label: "layout", expr: "{-hud}" }],
        stmt: (g, n) => `set {-hud} to create hud layout ${g.val(n, "path", '"panorama/layout/custom_game/hud.vxml_c"')}`
    },
    act_hud_class: {
        cat: "Panorama HUD", title: "HUD Set Class", kind: "act",
        ins: [
            { id: "exec", type: "exec", label: "" },
            { id: "cls", type: "data", label: "Class", def: '"visible"' },
            { id: "panel", type: "data", label: "Panel", def: '"root"' },
            { id: "on", type: "data", label: "On", def: "true" },
            { id: "player", type: "data", label: "Player", def: "player" },
            { id: "layout", type: "data", label: "Layout", def: "{-hud}" }
        ],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `hud set class ${g.val(n, "cls", '"visible"')} on ${g.val(n, "panel", '"root"')} to ${g.val(n, "on", "true")} for ${g.val(n, "player", "player")} on ${g.val(n, "layout", "{-hud}")}`
    },
    act_hud_var: {
        cat: "Panorama HUD", title: "HUD Set Var", kind: "act",
        ins: [
            { id: "exec", type: "exec", label: "" },
            { id: "name", type: "data", label: "Var", def: '"title"' },
            { id: "panel", type: "data", label: "Panel", def: '"lbl"' },
            { id: "val", type: "data", label: "Value", def: '"Hello"' },
            { id: "player", type: "data", label: "Player", def: "player" },
            { id: "layout", type: "data", label: "Layout", def: "{-hud}" }
        ],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `hud set var ${g.val(n, "name", '"title"')} on ${g.val(n, "panel", '"lbl"')} to ${g.val(n, "val", '"Hello"')} for ${g.val(n, "player", "player")} on ${g.val(n, "layout", "{-hud}")}`
    },
    act_hud_input: {
        cat: "Panorama HUD", title: "HUD Input Capture", kind: "act",
        ins: [
            { id: "exec", type: "exec", label: "" },
            { id: "on", type: "data", label: "Capture", def: "true" },
            { id: "player", type: "data", label: "Player", def: "player" },
            { id: "layout", type: "data", label: "Layout", def: "{-hud}" }
        ],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `hud set input capture to ${g.val(n, "on", "true")} for ${g.val(n, "player", "player")} on ${g.val(n, "layout", "{-hud}")}`
    },
    pure_round: {
        cat: "Math & Vectors", title: "Round / Floor / Ceil", kind: "pure",
        fields: [{ id: "fn", type: "select", options: ["round", "floor", "ceil", "abs"], def: "round" }],
        ins: [{ id: "v", type: "data", label: "Val", def: "0" }],
        outs: [{ id: "out", type: "data", label: "Result", eval: (g, n) => `${n.fields.fn}(${g.val(n, "v", "0")})` }]
    },
    pure_text: {
        cat: "Values", title: "To Text", kind: "pure",
        ins: [{ id: "v", type: "data", label: "Val", def: "0" }],
        outs: [{ id: "out", type: "data", label: "Text", eval: (g, n) => `text(${g.val(n, "v", "0")})` }]
    },
    pure_server: {
        cat: "Values", title: "Server Info", kind: "pure",
        fields: [{ id: "info", type: "select", options: ["current map", "player count", "alive count", "ct count", "t count", "tick count", "tick interval", "server time", "max int", "freeze period", "game paused", "warmup period"], def: "current map" }],
        ins: [],
        outs: [{ id: "out", type: "data", label: "Value", eval: (g, n) => n.fields.info }]
    },
    pure_num: {
        cat: "Values", title: "To Number", kind: "pure",
        ins: [{ id: "v", type: "data", label: "Val", def: "arg-string" }],
        outs: [{ id: "out", type: "data", label: "Num", eval: (g, n) => `number(${g.val(n, "v", "0")})` }]
    },
    pure_holding: {
        cat: "Logic", title: "Holding Button", kind: "pure",
        fields: [{ id: "btn", type: "select", options: ["attack", "attack2", "speed", "jump", "duck", "use", "reload"], def: "attack2" }],
        ins: [{ id: "target", type: "data", label: "Player", def: "player" }],
        outs: [{ id: "out", type: "data", label: "Bool", eval: (g, n) => `${g.val(n, "target", "player")} is holding ${n.fields.btn}` }]
    },
    pure_forward: {
        cat: "Math & Vectors", title: "Forward Vector", kind: "pure",
        ins: [{ id: "target", type: "data", label: "Player", def: "player" }],
        outs: [{ id: "out", type: "data", label: "Dir", eval: (g, n) => `forward vector of ${g.val(n, "target", "player")}` }]
    },
    pure_repeat: {
        cat: "Values", title: "Repeat Text", kind: "pure",
        ins: [{ id: "str", type: "data", label: "Text", def: '"█"' }, { id: "n", type: "data", label: "Times", def: "10" }],
        outs: [{ id: "out", type: "data", label: "Result", eval: (g, n) => `repeat ${g.val(n, "str", '"█"')} ${g.val(n, "n", "10")} times` }]
    },
    act_del_pvar: {
        cat: "Variables", title: "Delete Player Var", kind: "act",
        fields: [{ id: "name", type: "text", def: "noise", label: "name" }],
        ins: [{ id: "exec", type: "exec", label: "" }, { id: "player", type: "data", label: "Player", def: "player" }],
        outs: [{ id: "exec", type: "exec", label: "" }],
        stmt: (g, n) => `delete {-${n.fields.name || "var"}::%${g.val(n, "player", "player")}'s slot%}`
    },
    note_comment: {
        cat: "Utility", title: "Note", kind: "note",
        fields: [{ id: "text", type: "text", def: "group note...", label: "" }],
        ins: [],
        outs: []
    }
};
