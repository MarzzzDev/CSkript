const vscode = require("vscode");
const events = require("./events.json");

const PROPERTIES = [
    ["health", "Player/entity current HP (read/write)"],
    ["max health", "Player/entity max HP (read/write)"],
    ["armor", "Player armor value (read/write)"],
    ["has helmet", "Whether player has helmet (read/write)"],
    ["has defuser", "Whether player has defuse kit (read/write)"],
    ["name", "Player display name (read/write)"],
    ["slot", "Player slot index (read)"],
    ["userid", "Player userid (read)"],
    ["steamid", "Player SteamID64 (read)"],
    ["steamid2", "Player SteamID2 (read)"],
    ["steamid3", "Player SteamID3 (read)"],
    ["ip", "Player IP address (read)"],
    ["team", "Team number: 2 = T, 3 = CT, 1 = Spec (read/write)"],
    ["clan", "Player clan tag (read/write)"],
    ["ping", "Player ping in ms (read)"],
    ["score", "Player scoreboard score (read/write)"],
    ["mvps", "Player MVP count (read/write)"],
    ["kills", "Player kills (read/write)"],
    ["deaths", "Player deaths (read/write)"],
    ["assists", "Player assists (read/write)"],
    ["damage dealt", "Player damage dealt (read)"],
    ["money", "Player cash (read/write)"],
    ["fov", "Player FOV (read/write)"],
    ["gravity", "Gravity scale, 1.0 = normal (read/write)"],
    ["speed", "Velocity modifier, 1.0 = normal (read/write)"],
    ["velocity", "3D velocity vector (read/write)"],
    ["origin", "3D world position vector (read/write)"],
    ["eye position", "3D eye world position (read)"],
    ["eye angles", "Player eye angle(pitch, yaw, roll) (read/write)"],
    ["angles", "Entity/player angles (write)"],
    ["rotation", "Entity/player rotation (read/write)"],
    ["view offset", "Eye offset vector (read)"],
    ["aim position", "World point player is aiming at (read)"],
    ["aim entity", "Entity player is aiming at (read)"],
    ["aim target", "Target player in crosshair (read)"],
    ["active weapon", "Player's currently held weapon entity (read)"],
    ["weapon count", "Number of weapons held (read)"],
    ["pawn", "Player CCSPlayerPawn entity (read)"],
    ["controller", "Player CCSPlayerController (read)"],
    ["alive", "Whether player is alive (read)"],
    ["on ground", "Whether player is on ground (read)"],
    ["in air", "Whether player is airborne (read)"],
    ["in buyzone", "Whether player is in buyzone (read)"],
    ["scoped", "Whether player is scoped (read)"],
    ["ducking", "Whether player is crouching (read)"],
    ["frozen", "Freeze player movement (read/write)"],
    ["noclip", "Toggle noclip (write)"],
    ["godmode", "Toggle godmode (write)"],
    ["invisible", "Toggle render invisibility (write)"],
    ["glowing", "Whether player has an active server-side glow (read)"],
    ["hidden", "Whether player/entity is hidden via CheckTransmit (read)"],
    ["alpha", "Entity/player alpha 0..255 (write)"],
    ["model", "Model path .vmdl (read/write)"],
    ["scale", "Model scale multiplier (read/write)"],
    ["move type", "MoveType enum value (read/write)"],
    ["no block", "Disable player collisions (write)"],
    ["solid", "Toggle solid collisions (write)"],
    ["voice flags", "VoiceFlags bitmask (read/write)"],
    ["muted", "Voice mute state (read/write)"],
    ["gagged", "Chat gag state (read)"],
    ["buttons", "Current PlayerButtons bitmask (read)"],
    ["flash duration", "Flashbang duration (read/write)"],
    ["flash alpha", "Flashbang max alpha (read/write)"],
    ["clip", "Weapon current ammo in clip (read/write)"],
    ["clip2", "Weapon secondary clip (read)"],
    ["reserve", "Weapon reserve ammo (read/write)"],
    ["reserve ammo", "Weapon reserve ammo (read/write)"],
    ["max clip", "Weapon VData max clip size (read/write)"],
    ["max reserve", "Weapon VData max reserve ammo (read/write)"],
    ["weapon damage", "Weapon VData base damage (read/write)"],
    ["weapon range", "Weapon VData range (read/write)"],
    ["weapon speed", "Weapon VData movement speed (read/write)"],
    ["cycle time", "Weapon VData fire interval in seconds (read/write)"],
    ["armor ratio", "Weapon VData armor ratio (read/write)"],
    ["penetration", "Weapon VData wall penetration (read/write)"],
    ["headshot multiplier", "Weapon VData headshot damage multiplier (read/write)"],
    ["spread", "Weapon VData spread (read/write)"],
    ["bullets", "Weapon VData bullets per shot (read/write)"],
    ["is full auto", "Weapon VData full auto bool (read/write)"],
    ["weapon price", "Weapon VData buy price (read/write)"],
    ["kill award", "Weapon VData kill money reward (read/write)"],
    ["next attack", "Next primary attack tick (read/write)"],
    ["next primary attack", "Next primary attack tick (read/write)"],
    ["next secondary attack", "Next secondary attack tick (read/write)"],
    ["designer name", "Entity designer classname (read)"],
    ["classname", "Entity classname (read)"],
    ["handle", "Entity handle (read)"],
    ["index", "Entity index (read)"],
    ["owner", "Entity owner (read)"],
    ["flags", "Entity flags (read)"],
    ["hit", "Trace result bool (read)"],
    ["fraction", "Trace hit fraction 0..1 (read)"],
    ["point", "Trace impact 3D vector (read)"],
    ["hit point", "Trace impact 3D vector (read)"],
    ["end pos", "Trace end 3D vector (read)"],
    ["normal", "Trace surface normal vector (read)"],
    ["entity", "Trace hit entity (read)"],
    ["x", "Vector X component (read)"],
    ["y", "Vector Y component (read)"],
    ["z", "Vector Z component (read)"],
    ["length", "Vector magnitude (read)"],
    ["length squared", "Vector squared magnitude (read)"],
    ["normalized", "Unit-length vector (read)"],
    ["pitch", "Angle pitch (read)"],
    ["yaw", "Angle yaw (read)"],
    ["roll", "Angle roll (read)"]
];

const STATES = [
    "valid", "set", "null", "true", "false", "dead", "alive", "connected",
    "bot", "human", "frozen", "scoped", "ducking", "muted", "gagged",
    "glowing", "hidden", "empty", "a number", "on ground", "in air",
    "in buyzone", "holding", "in group", "active", "ready"
];

const BUTTONS = [
    "attack", "attack2", "jump", "duck", "use", "reload",
    "speed", "forward", "back", "left", "right", "score", "inspect"
];

const COLORS = [
    "default", "white", "darkred", "green", "lightyellow", "lightblue",
    "olive", "lime", "red", "lightpurple", "purple", "grey", "yellow",
    "gold", "silver", "blue", "darkblue", "bluegrey", "magenta", "lightred", "orange"
];

const WEAPONS = [
    "weapon_ak47", "weapon_m4a1", "weapon_m4a1_silencer", "weapon_awp",
    "weapon_deagle", "weapon_glock", "weapon_usp_silencer", "weapon_hkp2000",
    "weapon_p250", "weapon_fiveseven", "weapon_tec9", "weapon_cz75a",
    "weapon_elite", "weapon_revolver", "weapon_famas", "weapon_galilar",
    "weapon_aug", "weapon_sg556", "weapon_ssg08", "weapon_scar20", "weapon_g3sg1",
    "weapon_mac10", "weapon_mp9", "weapon_mp7", "weapon_mp5sd", "weapon_ump45",
    "weapon_p90", "weapon_bizon", "weapon_nova", "weapon_xm1014", "weapon_mag7",
    "weapon_sawedoff", "weapon_m249", "weapon_negev", "weapon_knife", "weapon_taser",
    "weapon_hegrenade", "weapon_flashbang", "weapon_smokegrenade", "weapon_molotov",
    "weapon_incgrenade", "weapon_decoy", "weapon_c4", "weapon_healthshot",
    "item_kevlar", "item_assaultsuit", "item_defuser"
];

const PERMISSIONS = [
    "@css/root", "@css/generic", "@css/ban", "@css/kick", "@css/slay",
    "@css/changemap", "@css/cvar", "@css/config", "@css/chat", "@css/vote",
    "@css/rcon", "@css/cheats", "@css/reservation", "@css/vip"
];

const CS2_COMMANDS = [
    "jointeam", "kill", "drop", "buy", "autobuy", "rebuy", "spectate",
    "radio", "radio1", "radio2", "radio3", "say", "say_team",
    "+lookatweapon", "callvote", "noclip", "buymenu", "lastinv"
];

const ENTITY_OUTPUTS = [
    "OnStartTouch", "OnEndTouch", "OnTrigger", "OnPressed", "OnDamaged",
    "OnBreak", "OnOpen", "OnClose", "OnPlayerPickup", "OnSpawn", "OnKilled",
    "OnUser1", "OnUser2", "OnUser3", "OnUser4"
];

const VIS_SCOPES = [
    ["enemies", "Enemy team players"],
    ["all", "All players"],
    ["teammates", "Teammates only"],
    ["player", "Current event player"],
    ["sender", "Command sender"],
    ["attacker", "Event attacker"],
    ["victim", "Event victim"],
    ["loop-player", "Current loop player"]
];

const COMMON_SOUNDS = [
    "sounds/ui/panorama/round_report_round_won_01.vsnd",
    "sounds/weapons/c4/c4_beep2.vsnd",
    "sounds/weapons/c4/c4_click.vsnd",
    "sounds/weapons/hegrenade/hegrenade_detonate_02.vsnd",
    "sounds/weapons/hegrenade/grenade_throw.vsnd",
    "sounds/buttons/blip1.vsnd"
];

const COMMON_PARTICLES = [
    "particles/explosions_fx/explosion_c4_500.vpcf",
    "particles/explosions_fx/bumpmine_detonate.vpcf",
    "particles/burning_fx/burning_character.vpcf",
    "particles/burning_fx/barrel_burning_engine_fire.vpcf",
    "particles/burning_fx/barrel_burning_trail.vpcf",
    "particles/burning_fx/barrel_burning_engine_smoke.vpcf"
];

const COMMON_CONVARS = [
    "sv_gravity", "sv_cheats", "sv_airaccelerate", "sv_enablebunnyhopping", "sv_autobunnyhopping",
    "sv_infinite_ammo", "sv_alltalk", "sv_full_alltalk", "mp_roundtime", "mp_freezetime",
    "mp_warmuptime", "mp_maxrounds", "mp_restartgame", "mp_friendlyfire", "mp_buytime",
    "mp_startmoney", "mp_maxmoney", "mp_respawn_on_death_t", "mp_respawn_on_death_ct",
    "mp_teammates_are_enemies", "mp_autoteambalance", "mp_limitteams", "bot_quota", "bot_stop"
];

const COMMON_MAPS = [
    "de_dust2", "de_mirage", "de_inferno", "de_nuke", "de_anubis",
    "de_ancient", "de_overpass", "de_vertigo", "de_train", "cs_office", "cs_italy"
];

const SCHEMA_CLASSES = [
    "CBaseEntity", "CBaseModelEntity", "CCSPlayerPawn", "CCSPlayerPawnBase",
    "CCSPlayerController", "CBasePlayerWeapon", "CCSWeaponBase", "CPlantedC4", "CCSGameRules"
];

const SEND_MODES = [
    ["chat", 'chat " ${1:message}" to ${2:sender}', "Send chat message"],
    ["center", 'center "${1:message}" to ${2:sender}', "Send center text"],
    ["center html", 'center html "<font color=\'red\'>${1:text}</font>" to ${2:sender}', "Send center HTML HUD"],
    ["center alert", 'center alert "${1:alert}" to ${2:sender}', "Send center alert banner"],
    ["console", 'console "${1:message}" to ${2:sender}', "Send to player console"]
];

const BROADCAST_MODES = [
    ["chat", 'chat " ${1:message}"', "Broadcast chat message"],
    ["center", 'center "${1:message}"', "Broadcast center text"],
    ["center html", 'center html "${1:<b>text</b>}"', "Broadcast center HTML HUD"],
    ["center alert", 'center alert "${1:alert}"', "Broadcast center alert"],
    ["console", 'console "${1:message}"', "Broadcast to all consoles"]
];

const SPAWN_MODES = [
    ["particle", 'particle "${1:particles/explosions_fx/explosion_c4_500.vpcf}" at ${2:sender\'s origin} for ${3:3} seconds', "Spawn CS2 particle"],
    ["light", "light at ${1:sender's eye position} color ${2:255 200 100} brightness ${3:3} radius ${4:250} for ${5:5} seconds", "Spawn dynamic light"],
    ["prop", 'prop "${1:models/props/de_inferno/hr_i/missile/missile_02.vmdl}" at ${2:sender\'s eye position} for ${3:10} seconds', "Spawn dynamic prop"],
    ["entity", 'entity "${1:chicken}" at ${2:sender\'s origin} for ${3:20} seconds', "Spawn entity by designer name"]
];

const DRAW_MODES = [
    ["beam", "beam from ${1:sender's eye position} to ${2:victim's origin} width ${3:3} color ${4:255 0 0} for ${5:1} seconds", "Draw 3D beam"],
    ["text", 'text "${1:hello}" at ${2:sender\'s origin} size ${3:42} color ${4:255 255 255} for ${5:5} seconds', "Draw 3D world text"]
];

const CANCEL_MODES = [
    ["event", "event", "Cancel event (inside on pre <event>)"],
    ["damage", "damage", "Block damage (inside on player take damage)"],
    ["chat", "chat", "Block chat message (inside on chat)"],
    ["command", "command", "Block command (inside on command)"],
    ["output", "output", "Block entity output (inside on entity output)"],
    ["timer", 'timer "${1:name}"', "Cancel named timer"]
];

const GIVE_MODES = [
    ["named item", 'named item "${1:weapon_ak47}" to ${2:sender}', "Give weapon or item"],
    ["money", "money ${1:1000} to ${2:sender}", "Give cash"],
    ["armor", "armor ${1:100} to ${2:sender}", "Give armor"]
];

const CAST_TYPES = [
    ["player", "Cast to CCSPlayerController"],
    ["player pawn", "Cast to CCSPlayerPawn"],
    ["number", "Cast to number"],
    ["string", "Cast to string"]
];

const SCHEMA_TYPES = ["int", "float", "bool", "string"];

const DURATIONS = [
    ["tick", "tick:\n    $0", "Every server tick (64/sec)"],
    ["0.1 seconds", "0.1 seconds:\n    $0", "100ms interval"],
    ["0.5 seconds", "0.5 seconds:\n    $0", "500ms interval"],
    ["1 seconds", "1 seconds:\n    $0", "1 second"],
    ["5 seconds", "5 seconds:\n    $0", "5 seconds"],
    ["10 ticks", "10 ticks:\n    $0", "10 server ticks"],
    ["1 minutes", "1 minutes:\n    $0", "1 minute"]
];

const LOOPS = [
    ["all players", "all players:\n    $0", "Binds loop-player"],
    ["all alive players", "all alive players:\n    $0", "Binds loop-player"],
    ["all dead players", "all dead players:\n    $0", "Binds loop-player"],
    ["all bots", "all bots:\n    $0", "Binds loop-player"],
    ["all humans", "all humans:\n    $0", "Binds loop-player"],
    ["all terrorists", "all terrorists:\n    $0", "Binds loop-player"],
    ["all counter-terrorists", "all counter-terrorists:\n    $0", "Binds loop-player"],
    ["all spectators", "all spectators:\n    $0", "Binds loop-player"],
    ["all weapons of", "all weapons of ${1:player}:\n    $0", "Binds loop-weapon"],
    ["all projectiles", "all projectiles:\n    $0", "Binds loop-entity (grenades/mollies in flight)"],
    ["all entities", "all entities:\n    $0", "Binds loop-entity"],
    ["all entities of", 'all entities of "${1:chicken}":\n    $0', "Filter entities by designer name"],
    ["players within", "players within ${1:300} of ${2:sender's origin}:\n    $0", "Binds loop-player, loop-distance"],
    ["alive players within", "alive players within ${1:300} of ${2:sender's origin}:\n    $0", "Binds loop-player, loop-distance"],
    ["entities within", "entities within ${1:300} of ${2:sender's origin}:\n    $0", "Binds loop-entity, loop-distance"],
    ["N times", "${1:8} times:\n    $0", "Binds loop-number (1..N)"],
    ["{list::*}", "{${1:-list}::*}:\n    $0", "Binds loop-index, loop-value"]
];

const STATEMENTS = [
    ["command", 'command "${1:name}":\n    if sender is not valid then stop\n    $0', "Register !name, /name, and css_name"],
    ["command with aliases", 'command "${1:name}" with aliases "${2:a1}", "${3:a2}":\n    if sender is not valid then stop\n    $0', "Register command with aliases"],
    ["on", "on ${1:player death}:\n    $0", "Hook any of the 272 CS2 events or listeners"],
    ["on pre", "on pre ${1:player team}:\n    dont broadcast\n    $0", "Pre-hook a CS2 game event (cancel event / dont broadcast)"],
    ["on command", 'on command "${1:jointeam}":\n    $0', "Intercept built-in CS2 command (cancel command)"],
    ["on entity output", 'on entity output "${1:OnPressed}" of "${2:func_button}":\n    $0', "Hook Source 2 entity I/O output"],
    ["on custom event", 'on custom event "${1:my_event}":\n    $0', "Listen for custom cross-script event"],
    ["on load", "on load:\n    $0", "Runs when script loads or reloads"],
    ["on unload", "on unload:\n    $0", "Runs before script reloads or unloads"],
    ["every", "every ${1:1} ${2|seconds,ticks,minutes,ms|}:\n    $0", "Repeating timer trigger"],
    ["every tick", "every tick:\n    $0", "Run every server tick (64x/sec)"],
    ["options", "options:\n    ${1:key}: ${2:value}", "File-scoped compile-time options ({@key})"],
    ["function", 'function "${1:name}":\n    set {_p} to arg 1\n    $0', "Define a reusable function"],
    ["menu", 'menu "${1:name}":\n    title: "${2:Menu Title}"\n    option "${3:Option 1}":\n        $0', "Define chat/HTML/console menu"],
    ["if", "if ${1:sender is valid}:\n    $0", "Conditional block"],
    ["if ... then", "if ${1:sender is valid and alive} then:\n    $0", "Conditional block with then"],
    ["if ... then stop", "if ${1:sender is not valid or dead} then stop", "Inline guard clause"],
    ["else if", "else if ${1:condition}:\n    $0", "Else-if branch"],
    ["else", "else:\n    $0", "Else branch"],
    ["loop", "loop all ${1|players,alive players,dead players,terrorists,counter-terrorists,bots,humans|}:\n    $0", "Loop over players/entities/lists"],
    ["loop players within", "loop alive players within ${1:300} of ${2:sender's origin}:\n    $0", "Radius loop (binds loop-player, loop-distance)"],
    ["while", "while ${1:{_i} < 10}:\n    $0", "While loop (max 10k iterations)"],
    ["break", "break", "Break out of enclosing loop/while"],
    ["exit loop", "exit loop", "Break out of enclosing loop/while"],
    ["continue", "continue", "Skip to next loop iteration"],
    ["after", "after ${1:1} ${2|seconds,ticks,ms|}:\n    $0", "Run block once after delay (supports dynamic vars)"],
    ["start timer", 'start timer "${1:name}" ${2|every,after|} ${3:2} seconds:\n    $0', "Start a named timer"],
    ["cancel timer", 'cancel timer "${1:name}"', "Cancel a named timer"],
    ["on next frame", "on next frame:\n    $0", "Run on the next server frame"],
    ["on next world update", "on next world update:\n    $0", "Run on the next world update"],
    ["run on tick", "run on tick tick count + ${1:64}:\n    $0", "Schedule block on a specific tick"],
    ["stop", "stop", "Stop executing current trigger/function"],
    ["return", "return ${1:value}", "Return a value from a function"],
    ["call", 'call "${1:func_name}" with ${2:sender}', "Call a CSkript function"],
    ["call event", 'call event "${1:my_event}" with ${2:sender}', "Fire a custom cross-script event"],
    ["set", "set ${1:{_var}} to ${2:0}", "Assign variable or property"],
    ["add", "add ${1:1} to ${2:{_var}}", "Add to number or append to list"],
    ["subtract", "subtract ${1:1} from ${2:{_var}}", "Subtract from number"],
    ["multiply", "multiply ${1:{_var}} by ${2:2}", "Multiply variable"],
    ["divide", "divide ${1:{_var}} by ${2:2}", "Divide variable"],
    ["remove from list", 'remove ${1:"item"} from ${2:{_list::*}}', "Remove entry from list"],
    ["sort", "sort ${1:{_list::*}}", "Sort list entries ascending"],
    ["sort descending", "sort ${1:{_list::*}} descending", "Sort list entries descending"],
    ["reverse", "reverse ${1:{_list::*}}", "Reverse list order"],
    ["shuffle", "shuffle ${1:{_list::*}}", "Shuffle list entries"],
    ["split", 'split ${1:arg-string} by "${2:,}" into {${3:_parts}::*}', "Split string into a list"],
    ["clear", "clear ${1:{_list::*}}", "Clear entire list"],
    ["delete", "delete ${1:{_var}}", "Delete variable or list entry"],
    ["set cooldown", 'set cooldown "${1:name}" of ${2:sender} to ${3:3} seconds', "Set per-player cooldown"],
    ["delete cooldown", 'delete cooldown "${1:name}" of ${2:sender}', "Clear per-player cooldown"],
    ["glow", "glow ${1:player} color ${2:0} ${3:255} ${4:60} range ${5:5000} for ${6|enemies,all,teammates|}", "Apply server-side glow outline to player"],
    ["unglow", "unglow ${1:player}", "Remove glow outline from player"],
    ["unglow all", "unglow all", "Remove all active glow outlines"],
    ["show glow", "show glow of ${1:target} to ${2|all,enemies,teammates,sender|}", "Allow viewer(s) to see target's glow"],
    ["hide glow", "hide glow of ${1:target} from ${2|all,enemies,teammates,sender|}", "Hide target's glow from viewer(s)"],
    ["set glow viewer", "set glow viewer ${1:sender} to ${2|true,false|}", "Toggle global glow visibility for a viewer"],
    ["hide from", "hide ${1:player} from ${2|enemies,all,teammates,sender|}", "Hide player/entity via CheckTransmit"],
    ["show to", "show ${1:player} to ${2|enemies,all,teammates,sender|}", "Show hidden player/entity via CheckTransmit"],
    ["clear visibility", "clear visibility of ${1:player}", "Clear CheckTransmit hide rules for target"],
    ["clear all visibility", "clear all visibility", "Clear all CheckTransmit hide rules"],
    ["create menu", 'create menu "${1:name}" titled "${2:Menu Title}"', "Create a dynamic runtime menu"],
    ["add option", 'add option "${1:Label}" to menu "${2:name}" running "${3:func}" with ${4:sender}', "Add option to a dynamic menu"],
    ["clear menu", 'clear menu "${1:name}"', "Clear all options from a menu"],
    ["heal", "heal ${1:player} by ${2:25}", "Heal player"],
    ["kill", "kill ${1:victim}", "Kill player"],
    ["slay", "slay ${1:player}", "Slay player (alias for kill)"],
    ["respawn", "respawn ${1:player}", "Respawn player"],
    ["kick", "kick ${1:player}", "Kick player from server"],
    ["ban", "ban ${1:player} for ${2:10} minutes", "Ban player"],
    ["disconnect", "disconnect ${1:player}", "Disconnect player"],
    ["switch team", "switch ${1:player} to team ${2|2,3,1|}", "Switch player team (2=T, 3=CT, 1=Spec)"],
    ["change team", "change team of ${1:player} to ${2|2,3,1|}", "Change player team"],
    ["freeze", "freeze ${1:player}", "Freeze player"],
    ["unfreeze", "unfreeze ${1:player}", "Unfreeze player"],
    ["noclip", "noclip ${1:player}", "Enable noclip"],
    ["unnoclip", "unnoclip ${1:player}", "Disable noclip"],
    ["blind", "blind ${1:player} for ${2:3} seconds", "Blind player"],
    ["unblind", "unblind ${1:player}", "Unblind player"],
    ["slap", "slap ${1:player} for ${2:5} damage with force ${3:400}", "Slap player"],
    ["push", "push ${1:player} with ${2:vector(0, 0, 500)}", "Push player with velocity vector"],
    ["swap", "swap ${1:player} and ${2:other}", "Swap positions of two players"],
    ["bury", "bury ${1:player} by ${2:35}", "Bury player into floor"],
    ["unbury", "unbury ${1:player}", "Unbury player"],
    ["mute", "mute ${1:player}", "Voice mute player"],
    ["unmute", "unmute ${1:player}", "Unmute player"],
    ["gag", "gag ${1:player}", "Chat gag player"],
    ["ungag", "ungag ${1:player}", "Ungag player"],
    ["silence", "silence ${1:player}", "Mute and gag player"],
    ["unsilence", "unsilence ${1:player}", "Unmute and ungag player"],
    ["set listen override", "set listen override of ${1:p1} to ${2:p2} as ${3|default,mute,hear|}", "Override voice listening between players"],
    ["teleport", "teleport ${1:player} to ${2:vector(0, 0, 100)} with angles null and velocity null", "Teleport entity or player"],
    ["deal damage", "deal damage ${1:50} from ${2:attacker} to ${3:victim}", "Deal damage to victim"],
    ["deal schema take damage", "deal schema take damage ${1:50} from ${2:attacker} to ${3:victim}", "Deal native TakeDamage"],
    ["set killfeed icon", 'set killfeed icon of ${1:player} to "${2:knife}"', "Override killfeed weapon icon"],
    ["give named item", 'give named item "${1:weapon_ak47}" to ${2:sender}', "Give weapon or item to player"],
    ["give money", "give money ${1:1000} to ${2:player}", "Give cash to player"],
    ["take money", "take money ${1:500} from ${2:player}", "Take cash from player"],
    ["give armor", "give armor ${1:100} to ${2:player}", "Give armor to player"],
    ["strip weapons", "strip weapons from ${1:player}", "Strip all weapons from player"],
    ["remove weapon", 'remove weapon "${1:weapon_awp}" from ${2:player}', "Remove specific weapon"],
    ["drop active weapon", "drop ${1:player}'s active weapon", "Drop player's active weapon"],
    ["drop all weapons", "drop all weapons of ${1:player}", "Drop all weapons"],
    ["equip", 'equip "${1:weapon_knife}" for ${2:player}', "Equip weapon for player"],
    ["refill ammo", "refill ammo of ${1:player}", "Refill clip & reserve ammo"],
    ["send chat", 'send chat " ${1:message}" to ${2:sender}', "Send chat message"],
    ["send center", 'send center "${1:message}" to ${2:sender}', "Send center screen text"],
    ["send center html", 'send center html "<font color=\'red\'>${1:text}</font>" to ${2:sender}', "Send HTML center HUD"],
    ["send center alert", 'send center alert "${1:alert}" to ${2:sender}', "Send center alert banner"],
    ["send console", 'send console "${1:message}" to ${2:sender}', "Print to player's console"],
    ["broadcast", 'broadcast " ${1:message}"', "Broadcast chat message to all"],
    ["broadcast center", 'broadcast center "${1:message}"', "Broadcast center text to all"],
    ["broadcast center html", 'broadcast center html "${1:<b>text</b>}"', "Broadcast HTML center HUD to all"],
    ["broadcast center alert", 'broadcast center alert "${1:message}"', "Broadcast center alert to all"],
    ["broadcast console", 'broadcast console "${1:message}"', "Broadcast console message to all"],
    ["print", 'print "${1:log message}"', "Print to server console"],
    ["cancel chat", "cancel chat", "Block chat message (inside on chat)"],
    ["cancel event", "cancel event", "Cancel game event (inside on pre <event>)"],
    ["dont broadcast", "dont broadcast", "Suppress event broadcast (inside on pre <event>)"],
    ["cancel command", "cancel command", "Block command (inside on command)"],
    ["cancel output", "cancel output", "Block entity output (inside on entity output)"],
    ["open menu", 'open menu "${1:name}" for ${2:sender}', "Open chat menu"],
    ["open html menu", 'open html menu "${1:name}" for ${2:sender}', "Open HTML center menu"],
    ["open console menu", 'open console menu "${1:name}" for ${2:sender}', "Open console menu"],
    ["close menu", "close menu for ${1:sender}", "Close active menu"],
    ["set damage", "set damage to ${1:damage / 2}", "Modify damage (inside on player take damage)"],
    ["cancel damage", "cancel damage", "Block damage (inside on player take damage)"],
    ["spawn particle", 'spawn particle "${1:particles/explosions_fx/explosion_c4_500.vpcf}" at ${2:sender\'s origin} for ${3:3} seconds', "Spawn CS2 particle (binds last spawned)"],
    ["spawn particle on", 'spawn particle "${1:particles/burning_fx/burning_character.vpcf}" on ${2:player} for ${3:5} seconds', "Attach CS2 particle to entity"],
    ["spawn light", "spawn light at ${1:sender's eye position} color ${2:255 200 100} brightness ${3:3} radius ${4:250} for ${5:5} seconds", "Spawn dynamic light"],
    ["spawn prop", 'spawn prop "${1:models/props/de_inferno/hr_i/missile/missile_02.vmdl}" at ${2:sender\'s eye position} for ${3:10} seconds', "Spawn dynamic prop"],
    ["spawn entity", 'spawn entity "${1:chicken}" at ${2:sender\'s origin} for ${3:20} seconds', "Spawn entity by designer name"],
    ["play sound to", 'play sound "${1:sounds/ui/panorama/round_report_round_won_01.vsnd}" volume ${2:0.5} to ${3|player,sender,all|}', "Play sound to player or all"],
    ["play sound at", 'play sound "${1:sounds/weapons/hegrenade/hegrenade_detonate_02.vsnd}" volume ${2:0.8} at ${3:sender\'s origin}', "Play 3D positional sound"],
    ["play sound on", 'play sound "${1:SoundEventName}" volume ${2:0.8} on ${3:last spawned}', "Play 3D sound attached to entity"],
    ["draw beam", "draw beam from ${1:sender's eye position} to ${2:victim's origin} width ${3:3} color ${4:255 0 0} for ${5:1} seconds", "Draw 3D beam"],
    ["draw text", 'draw text "${1:hello}" at ${2:sender\'s origin} size ${3:42} color ${4:255 255 255} for ${5:5} seconds', "Draw 3D world text"],
    ["trace", "set {_hit} to trace from ${1:sender's eye position} to ${2:sender's eye position + forward vector of sender * 1000} ignoring ${3:sender}", "Raytrace 3D world"],
    ["color", "color ${1:last spawned} to ${2:255 80 80 255}", "Set entity RGBA color"],
    ["hide", "hide ${1:last spawned}", "Hide entity globally"],
    ["show", "show ${1:last spawned}", "Show entity globally"],
    ["scale", "scale ${1:last spawned} to ${2:1.5}", "Scale entity"],
    ["set model", 'set model of ${1:last spawned} to "${2:models/...}"', "Change entity model"],
    ["parent", "parent ${1:last spawned} to ${2:player}", "Attach entity to parent"],
    ["unparent", "unparent ${1:last spawned}", "Detach entity from parent"],
    ["remove", "remove ${1:last spawned}", "Delete entity from world"],
    ["fire input", 'fire input "${1:Open}" with "${2:}" on ${3:entity}', "Fire Hammer entity I/O input"],
    ["explode", "explode at ${1:sender's origin} damage ${2:100} radius ${3:300} knockback ${4:500} from ${5:sender}", "Create explosion with damage & knockback"],
    ["shake", "shake ${1:player} amplitude ${2:12} for ${3:2} seconds", "Screen shake player"],
    ["fade", "fade ${1:player} color ${2:255 0 0} ${3:180} for ${4:1} seconds", "Screen fade player"],
    ["precache", 'precache "${1:models/...}"', "Precache model/particle/sound (in on server precache resources)"],
    ["register", "register ${1:projectile} with handle ${2:last spawned's handle}, owner ${3:sender}", "Register custom entity group"],
    ["unregister", "unregister ${1:projectile} with handle ${2:loop-projectile's handle}", "Unregister custom entity entry"],
    ["grant permission", 'grant permission "${1:@css/vip}" to ${2:player}', "Grant CSS admin flag"],
    ["revoke permission", 'revoke permission "${1:@css/vip}" from ${2:player}', "Revoke CSS admin flag"],
    ["add to group", 'add ${1:player} to group "${2:#css/vip}"', "Add player to CSS group"],
    ["remove from group", 'remove ${1:player} from group "${2:#css/vip}"', "Remove player from CSS group"],
    ["set immunity", "set immunity of ${1:player} to ${2:50}", "Set CSS admin immunity"],
    ["set convar", 'set convar "${1:sv_gravity}" to ${2:400}', "Set server ConVar"],
    ["set fake convar", 'set fake convar "${1:sv_cheats}" to "${2:1}" for ${3:player}', "Replicate fake ConVar to one player"],
    ["execute command", 'execute command "${1:mp_restartgame 1}"', "Execute server console command"],
    ["execute client command", 'execute client command "${1:slot3}" for ${2:player}', "Execute client command"],
    ["execute client command from server", 'execute client command from server "${1:status}" for ${2:player}', "Execute client command from server"],
    ["terminate round", "terminate round in ${1:3} seconds with reason ${2:10}", "End current round"],
    ["set t score", "set t score to ${1:10}", "Set Terrorist team score"],
    ["set ct score", "set ct score to ${1:10}", "Set Counter-Terrorist team score"],
    ["defuse bomb", "defuse bomb", "Instantly defuse planted C4"],
    ["pause match", "pause match", "Pause match"],
    ["unpause match", "unpause match", "Unpause match"],
    ["change map", 'change map to "${1:de_mirage}"', "Change server map"],
    ["save variables", "save variables", "Flush saved {vars} to variables.json"],
    ["reload scripts", "reload scripts", "Reload all .cskript files"],
    ["set schema", 'set schema ${1|int,float,bool,string|} of ${2:player\'s pawn} class "${3:CBaseEntity}" field "${4:m_iHealth}" to ${5:200}', "Write raw Source 2 schema field"]
];

const EXPRESSIONS = [
    ["sender", "Command sender player (guard with is valid)"],
    ["player", "Event/listener main player"],
    ["victim", "Victim player in death/hurt/damage events"],
    ["attacker", "Attacker player in death/hurt/damage events"],
    ["activator", "Activator player/entity in on entity output"],
    ["caller", "Caller entity in on entity output"],
    ["output", "Output name in on entity output"],
    ["delay", "Output delay in on entity output"],
    ["command", "Command name in on command"],
    ["entity", "Entity in entity listeners"],
    ["entity 1", "First entity in on start touch"],
    ["entity 2", "Second entity in on start touch"],
    ["damage", "Damage amount in take damage hooks"],
    ["message", "Chat text in on chat"],
    ["team chat", "Bool: team chat in on chat"],
    ["pressed", "Pressed buttons in on buttons changed"],
    ["released", "Released buttons in on buttons changed"],
    ["target", "Target entity in on player use"],
    ["weapon", "Weapon name in death/hurt/fire events"],
    ["headshot", "Bool: headshot in player death"],
    ["dmg health", "Health damage in player hurt"],
    ["site", "Bombsite index in bomb events"],
    ["loop-player", "Current player in player loop"],
    ["loop-entity", "Current entity in entity loop"],
    ["loop-weapon", "Current weapon in weapon loop"],
    ["loop-number", "Current index (1..N) in N times loop"],
    ["loop-index", "Current key in list loop"],
    ["loop-value", "Current value in list loop"],
    ["loop-distance", "Distance in radius loop"],
    ["last spawned", "Most recently spawned entity"],
    ["arg-count", "Number of command arguments (command itself = 1)"],
    ["arg-string", "Full command argument string"],
    ["arg 1", "1st argument of command or function"],
    ["arg 2", "2nd argument of command or function"],
    ["floor(", "floor(${1:x})", "Round down"],
    ["ceil(", "ceil(${1:x})", "Round up"],
    ["round(", "round(${1:x})", "Round to nearest integer"],
    ["abs(", "abs(${1:x})", "Absolute value"],
    ["sqrt(", "sqrt(${1:x})", "Square root"],
    ["min(", "min(${1:a}, ${2:b})", "Minimum of two numbers"],
    ["max(", "max(${1:a}, ${2:b})", "Maximum of two numbers"],
    ["clamp(", "clamp(${1:v}, ${2:lo}, ${3:hi})", "Clamp value between lo and hi"],
    ["lerp(", "lerp(${1:a}, ${2:b}, ${3:t})", "Linear interpolation (numbers or vectors)"],
    ["sin(", "sin(${1:rad})", "Sine"],
    ["cos(", "cos(${1:rad})", "Cosine"],
    ["tan(", "tan(${1:rad})", "Tangent"],
    ["asin(", "asin(${1:x})", "Arcsine"],
    ["acos(", "acos(${1:x})", "Arccosine"],
    ["atan2(", "atan2(${1:y}, ${2:x})", "Atan2"],
    ["pow(", "pow(${1:a}, ${2:b})", "Power a^b"],
    ["log(", "log(${1:x})", "Natural logarithm"],
    ["exp(", "exp(${1:x})", "Exponential e^x"],
    ["sign(", "sign(${1:x})", "Sign (-1, 0, 1)"],
    ["deg(", "deg(${1:rad})", "Radians to degrees"],
    ["rad(", "rad(${1:deg})", "Degrees to radians"],
    ["number(", "number(${1:str})", "Parse string as number"],
    ["pi", "pi", "3.14159265..."],
    ["vector(", "vector(${1:0}, ${2:0}, ${3:0})", "Create 3D vector"],
    ["angle(", "angle(${1:0}, ${2:0}, ${3:0})", "Create 3D angle (pitch, yaw, roll)"],
    ["angle from", "angle from ${1:a} to ${2:b}", "Angle pointing from a to b"],
    ["distance between", "distance between ${1:a} and ${2:b}", "3D distance between vectors"],
    ["dot(", "dot(${1:a}, ${2:b})", "Vector dot product"],
    ["cross(", "cross(${1:a}, ${2:b})", "Vector cross product"],
    ["normalized vector(", "normalized vector(${1:x}, ${2:y}, ${3:z})", "Unit-length vector"],
    ["reflect", "reflect ${1:vec} across ${2:normal}", "Reflect vector across surface normal"],
    ["slide", "slide ${1:vec} along ${2:normal}", "Project/slide vector along surface"],
    ["random vector", "random vector", "Random unit 3D vector"],
    ["forward vector of", "forward vector of ${1:sender}", "Forward unit vector of player/angle"],
    ["right vector of", "right vector of ${1:sender}", "Right unit vector of player/angle"],
    ["up vector of", "up vector of ${1:sender}", "Up unit vector of player/angle"],
    ["eye position of", "eye position of ${1:sender}", "Player eye world position"],
    ["uppercase", "uppercase ${1:text}", "Convert string to uppercase"],
    ["lowercase", "lowercase ${1:text}", "Convert string to lowercase"],
    ["trim", "trim ${1:text}", "Trim whitespace"],
    ["length of", "length of ${1:text}", "String or vector length"],
    ["size of", "size of {${1:-list}::*}", "Number of entries in list"],
    ["first element of", "first element of {${1:-list}::*}", "First value in list"],
    ["last element of", "last element of {${1:-list}::*}", "Last value in list"],
    ["random element of", "random element of {${1:-list}::*}", "Random value from list"],
    ["replace", 'replace "${1:a}" with "${2:b}" in ${3:text}', "Replace substring"],
    ["substring of", "substring of ${1:text} from ${2:0} to ${3:5}", "Extract substring"],
    ["index of", 'index of "${1:a}" in ${2:text}', "Find substring index"],
    ["join", 'join {${1:-list}::*} with "${2:, }"', "Join list into string"],
    ["repeat", 'repeat "${1:|}" ${2:10} times', "Repeat string N times"],
    ["random number between", "random number between ${1:1} and ${2:10}", "Random float"],
    ["random integer between", "random integer between ${1:1} and ${2:10}", "Random integer"],
    ["player named", 'player named "${1:name}"', "Find player by name"],
    ["player with userid", "player with userid ${1:2}", "Find player by userid"],
    ["player with slot", "player with slot ${1:0}", "Find player by slot"],
    ["player with steamid", 'player with steamid "${1:7656119...}"', "Find player by SteamID64"],
    ["random player", "random player", "Random connected player"],
    ["random alive player", "random alive player", "Random alive player"],
    ["random terrorist", "random terrorist", "Random T player"],
    ["random alive terrorist", "random alive terrorist", "Random alive T player"],
    ["random ct", "random ct", "Random CT player"],
    ["random alive ct", "random alive ct", "Random alive CT player"],
    ["nearest player to", "nearest player to ${1:sender}", "Nearest player to player or vector"],
    ["server time", "server time", "Current server time"],
    ["unix time", "unix time", "Unix timestamp (seconds)"],
    ["tick interval", "tick interval", "Seconds per tick (1/64)"],
    ["tick count", "tick count", "Current server tick count"],
    ["engine time", "engine time", "Engine uptime"],
    ["frame time", "frame time", "Last frame delta time"],
    ["player count", "player count", "Connected player count"],
    ["alive count", "alive count", "Alive player count"],
    ["t count", "t count", "Terrorist player count"],
    ["ct count", "ct count", "Counter-Terrorist player count"],
    ["t score", "t score", "Terrorist round score"],
    ["ct score", "ct score", "Counter-Terrorist round score"],
    ["round number", "round number", "Current round number"],
    ["bomb planted", "bomb planted", "Bool: whether C4 is planted"],
    ["bomb time left", "bomb time left", "Seconds left on C4 timer"],
    ["bomb position", "bomb position", "3D position of planted C4"],
    ["map name", "map name", "Current map name"],
    ["max players", "max players", "Server max player slots"],
    ["freeze period", "freeze period", "Bool: in round freeze time"],
    ["warmup period", "warmup period", "Bool: in warmup"],
    ["game paused", "game paused", "Bool: match is paused"],
    ["entity count", "entity count", "Total world entities"],
    ["entity count of", 'entity count of "${1:chicken}"', "Count entities by designer name"],
    ["convar", 'convar "${1:sv_gravity}"', "Read server ConVar value"],
    ["client convar", 'client convar "${1:cl_interp}" of ${2:player}', "Read client ConVar"],
    ["immunity of", "immunity of ${1:player}", "Player CSS admin immunity"],
    ["cooldown", 'cooldown "${1:name}" of ${2:sender}', "Cooldown remaining seconds / is active / is ready"],
    ["schema", 'schema ${1|int,float,bool,string|} of ${2:player\'s pawn} class "${3:CBaseEntity}" field "${4:m_iHealth}"', "Read raw Source 2 schema field"],
    ["trace from", "trace from ${1:sender's eye position} to ${2:pos} ignoring ${3:sender}", "Raytrace 3D world"]
];

function scanDocumentSymbols(doc) {
    const text = doc.getText();
    const options = new Map();
    const vars = new Set();
    const funcs = new Map();
    const menus = new Map();
    const customEvents = new Map();

    let inOptions = false;
    const lines = text.split(/\r?\n/);
    for (let i = 0; i < lines.length; i++) {
        const raw = lines[i];
        const line = raw.trim();
        if (/^options\s*:/i.test(line)) { inOptions = true; continue; }
        if (inOptions) {
            if (/^\s+/.test(raw) && line && !line.startsWith("#")) {
                const om = line.match(/^([A-Za-z0-9_.-]+)\s*:/);
                if (om) options.set(om[1], i);
                continue;
            } else if (line) {
                inOptions = false;
            }
        }
        let m;
        if ((m = line.match(/^function\s+"([^"]+)"\s*:/i))) funcs.set(m[1], i);
        if ((m = line.match(/^menu\s+"([^"]+)"\s*:/i))) menus.set(m[1], i);
        if ((m = line.match(/^create\s+menu\s+"([^"]+)"/i))) menus.set(m[1], i);
        if ((m = line.match(/^on\s+custom\s+event\s+"([^"]+)"\s*:/i))) customEvents.set(m[1], i);
        for (const vm of raw.matchAll(/\{([_-]?[A-Za-z0-9_.:% -]+)\}/g)) {
            if (!vm[1].startsWith("@")) vars.add(vm[1]);
        }
    }
    return {
        options: [...options.keys()],
        optionLines: options,
        vars: [...vars],
        funcs: [...funcs.keys()],
        funcLines: funcs,
        menus: [...menus.keys()],
        menuLines: menus,
        customEvents: [...customEvents.keys()],
        customEventLines: customEvents
    };
}

function makeSnip(label, snip, detail, kind = vscode.CompletionItemKind.Snippet) {
    const it = new vscode.CompletionItem(label, kind);
    it.insertText = new vscode.SnippetString(snip);
    it.detail = detail;
    return it;
}

function updateDiagnostics(doc, collection) {
    if (doc.languageId !== "cskript") return;
    const diags = [];
    const { options } = scanDocumentSymbols(doc);
    const optSet = new Set(options);
    const lines = doc.getText().split(/\r?\n/);

    for (let i = 0; i < lines.length; i++) {
        const raw = lines[i];
        const trimmed = raw.trim();
        if (!trimmed || trimmed.startsWith("#")) continue;

        for (const m of raw.matchAll(/\{@([A-Za-z0-9_.-]+)\}/g)) {
            if (!optSet.has(m[1])) {
                const start = m.index;
                const range = new vscode.Range(i, start, i, start + m[0].length);
                diags.push(new vscode.Diagnostic(range, `Option "{@${m[1]}}" is not defined in this file's options: block.`, vscode.DiagnosticSeverity.Warning));
            }
        }

        if (/^(command|function|menu)\s+"[^"]+"(\s+(?:with\s+)?aliases\s+[^:#]+)?\s*$/i.test(trimmed) || (/^[^\s]/.test(raw) && /^(on|every)\s+[^:#]+$/i.test(trimmed))) {
            const range = new vscode.Range(i, 0, i, raw.length);
            diags.push(new vscode.Diagnostic(range, "Trigger block header should end with ':'", vscode.DiagnosticSeverity.Warning));
        }
    }
    collection.set(doc.uri, diags);
}

function activate(context) {
    const diagCollection = vscode.languages.createDiagnosticCollection("cskript");
    context.subscriptions.push(diagCollection);

    if (vscode.window.activeTextEditor) updateDiagnostics(vscode.window.activeTextEditor.document, diagCollection);
    context.subscriptions.push(
        vscode.workspace.onDidChangeTextDocument(e => updateDiagnostics(e.document, diagCollection)),
        vscode.workspace.onDidOpenTextDocument(doc => updateDiagnostics(doc, diagCollection))
    );

    const provider = vscode.languages.registerCompletionItemProvider(
        "cskript",
        {
            provideCompletionItems(doc, pos) {
                const linePrefix = doc.lineAt(pos).text.slice(0, pos.character);
                const items = [];

                if (/^\s*on\s+pre\s+[^:]*$/i.test(linePrefix)) {
                    for (const ev of events) {
                        items.push(makeSnip(ev, `${ev}:\n    $0`, "CS2 Pre-Event (supports cancel event / dont broadcast)", vscode.CompletionItemKind.Event));
                    }
                    return items;
                }

                if (/^\s*on\s+command\s+"[^"]*$/i.test(linePrefix)) {
                    for (const cmd of CS2_COMMANDS) {
                        const it = new vscode.CompletionItem(cmd, vscode.CompletionItemKind.Event);
                        it.detail = "CS2 Built-in Command";
                        items.push(it);
                    }
                    return items;
                }

                if (/^\s*on\s+entity\s+output\s+"[^"]*$/i.test(linePrefix)) {
                    for (const out of ENTITY_OUTPUTS) {
                        const it = new vscode.CompletionItem(out, vscode.CompletionItemKind.Event);
                        it.detail = "Source 2 Entity Output";
                        items.push(it);
                    }
                    return items;
                }

                if (/^\s*on\s+[^:]*$/i.test(linePrefix)) {
                    items.push(makeSnip("pre", "pre ${1:player team}:\n    $0", "Pre-hook a CS2 game event", vscode.CompletionItemKind.Keyword));
                    items.push(makeSnip("command", 'command "${1:jointeam}":\n    $0', "Intercept a built-in CS2 command", vscode.CompletionItemKind.Keyword));
                    items.push(makeSnip("entity output", 'entity output "${1:OnPressed}" of "${2:func_button}":\n    $0', "Hook a Source 2 entity I/O output", vscode.CompletionItemKind.Keyword));
                    items.push(makeSnip("custom event", 'custom event "${1:my_event}":\n    $0', "Listen for a custom script event", vscode.CompletionItemKind.Keyword));
                    items.push(makeSnip("unload", "unload:\n    $0", "Runs before script reloads or unloads", vscode.CompletionItemKind.Event));
                    for (const ev of events) {
                        items.push(makeSnip(ev, `${ev}:\n    $0`, "CS2 Event / Listener", vscode.CompletionItemKind.Event));
                    }
                    return items;
                }

                if (/^\s*loop\s+[^:]*$/i.test(linePrefix)) {
                    for (const [label, snip, desc] of LOOPS) {
                        items.push(makeSnip(label, snip, desc, vscode.CompletionItemKind.Keyword));
                    }
                    return items;
                }

                if (/^\s*(?:every|after)\s+[A-Za-z0-9. ]*$/i.test(linePrefix)) {
                    for (const [label, snip, desc] of DURATIONS) {
                        items.push(makeSnip(label, snip, desc, vscode.CompletionItemKind.Unit));
                    }
                    return items;
                }

                if (/^\s*send\s+[A-Za-z ]*$/i.test(linePrefix)) {
                    for (const [label, snip, desc] of SEND_MODES) {
                        items.push(makeSnip(label, snip, desc, vscode.CompletionItemKind.Keyword));
                    }
                    return items;
                }

                if (/^\s*broadcast\s+[A-Za-z ]*$/i.test(linePrefix)) {
                    for (const [label, snip, desc] of BROADCAST_MODES) {
                        items.push(makeSnip(label, snip, desc, vscode.CompletionItemKind.Keyword));
                    }
                    return items;
                }

                if (/^\s*spawn\s+[A-Za-z ]*$/i.test(linePrefix)) {
                    for (const [label, snip, desc] of SPAWN_MODES) {
                        items.push(makeSnip(label, snip, desc, vscode.CompletionItemKind.Keyword));
                    }
                    return items;
                }

                if (/^\s*draw\s+[A-Za-z ]*$/i.test(linePrefix)) {
                    for (const [label, snip, desc] of DRAW_MODES) {
                        items.push(makeSnip(label, snip, desc, vscode.CompletionItemKind.Keyword));
                    }
                    return items;
                }

                if (/^\s*cancel\s+[A-Za-z ]*$/i.test(linePrefix)) {
                    for (const [label, snip, desc] of CANCEL_MODES) {
                        items.push(makeSnip(label, snip, desc, vscode.CompletionItemKind.Keyword));
                    }
                    return items;
                }

                if (/^\s*give\s+[A-Za-z ]*$/i.test(linePrefix)) {
                    for (const [label, snip, desc] of GIVE_MODES) {
                        items.push(makeSnip(label, snip, desc, vscode.CompletionItemKind.Keyword));
                    }
                    return items;
                }

                if (/\bas\s+[A-Za-z ]*$/i.test(linePrefix)) {
                    for (const [typeName, desc] of CAST_TYPES) {
                        const it = new vscode.CompletionItem(typeName, vscode.CompletionItemKind.TypeParameter);
                        it.detail = desc;
                        items.push(it);
                    }
                    return items;
                }

                if (/\bschema\s+[A-Za-z]*$/i.test(linePrefix)) {
                    for (const st of SCHEMA_TYPES) {
                        const it = new vscode.CompletionItem(st, vscode.CompletionItemKind.TypeParameter);
                        it.detail = "Source 2 schema field type";
                        items.push(it);
                    }
                    return items;
                }

                if (/\b(?:client\s+|fake\s+)?convar\s+"[^"]*$/i.test(linePrefix)) {
                    for (const cv of COMMON_CONVARS) {
                        const it = new vscode.CompletionItem(cv, vscode.CompletionItemKind.Constant);
                        it.detail = "CS2 ConVar";
                        items.push(it);
                    }
                    return items;
                }

                if (/\bclass\s+"[^"]*$/i.test(linePrefix)) {
                    for (const cls of SCHEMA_CLASSES) {
                        const it = new vscode.CompletionItem(cls, vscode.CompletionItemKind.Class);
                        it.detail = "Source 2 Schema Class";
                        items.push(it);
                    }
                    return items;
                }

                if (/\bchange\s+map\s+to\s+"[^"]*$/i.test(linePrefix)) {
                    for (const mp of COMMON_MAPS) {
                        const it = new vscode.CompletionItem(mp, vscode.CompletionItemKind.Value);
                        it.detail = "CS2 Map";
                        items.push(it);
                    }
                    return items;
                }

                if (/'s\s+[A-Za-z ]*$/i.test(linePrefix)) {
                    for (const [prop, desc] of PROPERTIES) {
                        const it = new vscode.CompletionItem(prop, vscode.CompletionItemKind.Property);
                        it.detail = desc;
                        items.push(it);
                    }
                    return items;
                }

                if (/\bis\s+(?:not\s+)?holding\s+[A-Za-z0-9_]*$/i.test(linePrefix)) {
                    for (const btn of BUTTONS) {
                        const it = new vscode.CompletionItem(btn, vscode.CompletionItemKind.EnumMember);
                        it.detail = "CS2 PlayerButton";
                        items.push(it);
                    }
                    return items;
                }

                if (/\bis\s+(?:not\s+)?[A-Za-z ]*$/i.test(linePrefix)) {
                    for (const st of STATES) {
                        const it = new vscode.CompletionItem(st, vscode.CompletionItemKind.Keyword);
                        it.detail = "CSkript condition";
                        items.push(it);
                    }
                    return items;
                }

                if (/\b(?:call|running)\s+"[^"]*$/i.test(linePrefix)) {
                    const syms = scanDocumentSymbols(doc);
                    for (const fn of syms.funcs) {
                        const it = new vscode.CompletionItem(fn, vscode.CompletionItemKind.Function);
                        it.detail = "Script function";
                        items.push(it);
                    }
                    return items;
                }

                if (/\bcall\s+event\s+"[^"]*$/i.test(linePrefix)) {
                    const syms = scanDocumentSymbols(doc);
                    for (const ev of syms.customEvents) {
                        const it = new vscode.CompletionItem(ev, vscode.CompletionItemKind.Event);
                        it.detail = "Custom script event";
                        items.push(it);
                    }
                    return items;
                }

                if (/\b(?:open\s+(?:html\s+|console\s+|chat\s+)?menu|to\s+menu|clear\s+menu)\s+"[^"]*$/i.test(linePrefix)) {
                    const syms = scanDocumentSymbols(doc);
                    for (const mn of syms.menus) {
                        const it = new vscode.CompletionItem(mn, vscode.CompletionItemKind.Interface);
                        it.detail = "Script menu";
                        items.push(it);
                    }
                    return items;
                }

                if (/\bplay\s+sound\s+"[^"]*$/i.test(linePrefix)) {
                    for (const snd of COMMON_SOUNDS) {
                        const it = new vscode.CompletionItem(snd, vscode.CompletionItemKind.File);
                        it.detail = "CS2 Sound";
                        items.push(it);
                    }
                    return items;
                }

                if (/\bspawn\s+particle\s+"[^"]*$/i.test(linePrefix)) {
                    for (const fx of COMMON_PARTICLES) {
                        const it = new vscode.CompletionItem(fx, vscode.CompletionItemKind.File);
                        it.detail = "CS2 Particle";
                        items.push(it);
                    }
                    return items;
                }

                if (/"(?:weapon|item)_[a-z0-9_]*$/i.test(linePrefix)) {
                    for (const w of WEAPONS) {
                        const it = new vscode.CompletionItem(w, vscode.CompletionItemKind.Value);
                        it.detail = "CS2 Weapon / Item";
                        items.push(it);
                    }
                    return items;
                }

                if (/"@[a-z/]*$/i.test(linePrefix)) {
                    for (const perm of PERMISSIONS) {
                        const it = new vscode.CompletionItem(perm, vscode.CompletionItemKind.Constant);
                        it.detail = "CounterStrikeSharp permission flag";
                        items.push(it);
                    }
                    return items;
                }

                if (/\b(?:hide\s+(?:glow\s+of\s+)?.+\s+from|show\s+(?:glow\s+of\s+)?.+\s+to|glow\s+.+\s+for)\s+[A-Za-z-]*$/i.test(linePrefix)) {
                    for (const [scope, desc] of VIS_SCOPES) {
                        const it = new vscode.CompletionItem(scope, vscode.CompletionItemKind.EnumMember);
                        it.detail = desc;
                        items.push(it);
                    }
                    return items;
                }

                if (/\{@[A-Za-z0-9_.-]*$/.test(linePrefix)) {
                    const { options } = scanDocumentSymbols(doc);
                    for (const opt of options) {
                        const it = new vscode.CompletionItem(opt, vscode.CompletionItemKind.Constant);
                        it.detail = "Script option";
                        items.push(it);
                    }
                    return items;
                }

                if (/\{[_-]?[A-Za-z0-9_.:% -]*$/.test(linePrefix)) {
                    const syms = scanDocumentSymbols(doc);
                    for (const v of syms.vars) {
                        const it = new vscode.CompletionItem(v, vscode.CompletionItemKind.Variable);
                        it.detail = "Script variable";
                        items.push(it);
                    }
                    for (const opt of syms.options) {
                        const it = new vscode.CompletionItem(`@${opt}`, vscode.CompletionItemKind.Constant);
                        it.detail = "Script option";
                        items.push(it);
                    }
                    items.push(makeSnip("_local", "_${1:name}", "Local variable (trigger-scoped)", vscode.CompletionItemKind.Variable));
                    items.push(makeSnip("-global", "-${1:name}", "Runtime global (wiped on restart)", vscode.CompletionItemKind.Variable));
                    items.push(makeSnip("saved", "${1:name}", "Persistent global (saved to variables.json)", vscode.CompletionItemKind.Variable));
                    return items;
                }

                if (/%[A-Za-z' -]*$/.test(linePrefix)) {
                    for (const col of COLORS) {
                        const it = new vscode.CompletionItem(col, vscode.CompletionItemKind.Color);
                        it.detail = `CS2 chat color %${col}%`;
                        items.push(it);
                    }
                    for (const ph of ["sender's name", "player's name", "attacker's name", "victim's name", "weapon", "loop-player's name", "loop-index", "loop-value"]) {
                        const it = new vscode.CompletionItem(ph, vscode.CompletionItemKind.Variable);
                        it.detail = "String interpolation";
                        items.push(it);
                    }
                    return items;
                }

                for (const [label, snip, desc] of STATEMENTS) {
                    items.push(makeSnip(label, snip, desc, vscode.CompletionItemKind.Snippet));
                }

                for (const entry of EXPRESSIONS) {
                    if (entry.length === 2) {
                        const it = new vscode.CompletionItem(entry[0], vscode.CompletionItemKind.Variable);
                        it.detail = entry[1];
                        items.push(it);
                    } else {
                        items.push(makeSnip(entry[0], entry[1], entry[2], vscode.CompletionItemKind.Function));
                    }
                }

                const syms = scanDocumentSymbols(doc);
                for (const v of syms.vars) {
                    const it = new vscode.CompletionItem(`{${v}}`, vscode.CompletionItemKind.Variable);
                    it.detail = "Script variable";
                    items.push(it);
                }
                for (const opt of syms.options) {
                    const it = new vscode.CompletionItem(`{@${opt}}`, vscode.CompletionItemKind.Constant);
                    it.detail = "Script option";
                    items.push(it);
                }
                for (const fn of syms.funcs) {
                    items.push(makeSnip(`call "${fn}"`, `call "${fn}" with \${1:sender}`, "Script function", vscode.CompletionItemKind.Function));
                }
                for (const mn of syms.menus) {
                    items.push(makeSnip(`open menu "${mn}"`, `open menu "${mn}" for \${1:sender}`, "Script menu", vscode.CompletionItemKind.Interface));
                }

                return items;
            }
        },
        " ", "'", "%", "@", "{", '"', "_"
    );

    const hoverMap = new Map();
    for (const [k, d] of PROPERTIES) hoverMap.set(k, d);
    for (const [k, , d] of STATEMENTS) hoverMap.set(k, d);
    for (const entry of EXPRESSIONS) {
        hoverMap.set(entry[0].replace(/\($/, ""), entry.length === 2 ? entry[1] : entry[2]);
    }

    const hover = vscode.languages.registerHoverProvider("cskript", {
        provideHover(doc, pos) {
            const lineText = doc.lineAt(pos).text;
            const phraseRange = doc.getWordRangeAtPosition(pos, /[A-Za-z0-9_-]+(?:\s+[A-Za-z0-9_-]+){0,2}/);
            if (phraseRange) {
                const phrase = doc.getText(phraseRange).toLowerCase();
                if (hoverMap.has(phrase)) {
                    return new vscode.Hover(new vscode.MarkdownString(`**${phrase}** — ${hoverMap.get(phrase)}`));
                }
            }
            const range = doc.getWordRangeAtPosition(pos, /[A-Za-z0-9_-]+/);
            if (!range) return null;
            const word = doc.getText(range).toLowerCase();
            if (hoverMap.has(word)) {
                return new vscode.Hover(new vscode.MarkdownString(`**${word}** — ${hoverMap.get(word)}`));
            }
            const prevWord = lineText.slice(0, range.start.character).match(/([A-Za-z0-9_-]+)\s+$/);
            if (prevWord) {
                const two = `${prevWord[1].toLowerCase()} ${word}`;
                if (hoverMap.has(two)) {
                    return new vscode.Hover(new vscode.MarkdownString(`**${two}** — ${hoverMap.get(two)}`));
                }
            }
            return null;
        }
    });

    const defProvider = vscode.languages.registerDefinitionProvider("cskript", {
        provideDefinition(doc, pos) {
            const line = doc.lineAt(pos).text;
            const syms = scanDocumentSymbols(doc);

            const optRange = doc.getWordRangeAtPosition(pos, /\{@[A-Za-z0-9_.-]+\}/);
            if (optRange) {
                const name = doc.getText(optRange).slice(2, -1);
                if (syms.optionLines.has(name)) {
                    return new vscode.Location(doc.uri, new vscode.Position(syms.optionLines.get(name), 0));
                }
            }

            const strRange = doc.getWordRangeAtPosition(pos, /"[^"]+"/);
            if (strRange) {
                const name = doc.getText(strRange).slice(1, -1);
                const before = line.slice(0, strRange.start.character);
                if (/\b(?:call|running)\s+$/i.test(before) && syms.funcLines.has(name)) {
                    return new vscode.Location(doc.uri, new vscode.Position(syms.funcLines.get(name), 0));
                }
                if (/\bmenu\s+$/i.test(before) && syms.menuLines.has(name)) {
                    return new vscode.Location(doc.uri, new vscode.Position(syms.menuLines.get(name), 0));
                }
                if (/\bcall\s+event\s+$/i.test(before) && syms.customEventLines.has(name)) {
                    return new vscode.Location(doc.uri, new vscode.Position(syms.customEventLines.get(name), 0));
                }
            }
            return null;
        }
    });

    const symProvider = vscode.languages.registerDocumentSymbolProvider("cskript", {
        provideDocumentSymbols(doc) {
            const symbols = [];
            const lines = doc.getText().split(/\r?\n/);
            for (let i = 0; i < lines.length; i++) {
                const raw = lines[i];
                if (/^\s/.test(raw) || !raw.trim() || raw.trim().startsWith("#")) continue;
                const trimmed = raw.trim();
                let m;
                let name = null;
                let kind = vscode.SymbolKind.Event;
                if ((m = trimmed.match(/^command\s+"([^"]+)"/i))) {
                    name = `!${m[1]}`;
                    kind = vscode.SymbolKind.Method;
                } else if ((m = trimmed.match(/^function\s+"([^"]+)"/i))) {
                    name = m[1];
                    kind = vscode.SymbolKind.Function;
                } else if ((m = trimmed.match(/^menu\s+"([^"]+)"/i))) {
                    name = `menu ${m[1]}`;
                    kind = vscode.SymbolKind.Interface;
                } else if (/^options\s*:/i.test(trimmed)) {
                    name = "options";
                    kind = vscode.SymbolKind.Namespace;
                } else if ((m = trimmed.match(/^(on|every)\s+([^:#]+)/i))) {
                    name = `${m[1]} ${m[2].trim()}`;
                    kind = vscode.SymbolKind.Event;
                }
                if (name) {
                    const range = new vscode.Range(i, 0, i, raw.length);
                    symbols.push(new vscode.DocumentSymbol(name, "", kind, range, range));
                }
            }
            return symbols;
        }
    });

    context.subscriptions.push(provider, hover, defProvider, symProvider);
}

function deactivate() {}

module.exports = { activate, deactivate };
