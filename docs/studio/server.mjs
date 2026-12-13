import http from "node:http";
import fs from "node:fs";
import path from "node:path";
import crypto from "node:crypto";
import { execFile } from "node:child_process";
import { fileURLToPath } from "node:url";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const DOCS_ROOT = fs.existsSync(path.join(__dirname, "..", "events.js"))
    ? path.resolve(__dirname, "..")
    : __dirname;

const PORT = Number(process.env.PORT || 5188);

function findS2V() {
    const tries = [
        process.env.S2V_CLI,
        path.join(__dirname, "s2v", "Source2Viewer-CLI.exe"),
        path.join(__dirname, "Source2Viewer-CLI.exe"),
        "C:/cs2-dev/s2v/Source2Viewer-CLI.exe"
    ].filter(Boolean);
    return tries.find(p => fs.existsSync(p)) || "";
}

function findVpk() {
    const tries = [];
    const custom = (process.env.CS2_DIR || process.env.CS2_VPK || "").trim().replace(/^["']|["']$/g, "").replace(/\\/g, "/").replace(/\/+$/, "");
    if (custom) {
        tries.push(
            custom,
            `${custom}/game/csgo/pak01_dir.vpk`,
            `${custom}/csgo/pak01_dir.vpk`,
            `${custom}/pak01_dir.vpk`
        );
    }
    tries.push(
        "C:/Program Files (x86)/Steam/steamapps/common/Counter-Strike Global Offensive/game/csgo/pak01_dir.vpk",
        "C:/Program Files/Steam/steamapps/common/Counter-Strike Global Offensive/game/csgo/pak01_dir.vpk",
        "D:/SteamLibrary/steamapps/common/Counter-Strike Global Offensive/game/csgo/pak01_dir.vpk",
        "E:/SteamLibrary/steamapps/common/Counter-Strike Global Offensive/game/csgo/pak01_dir.vpk",
        "F:/SteamLibrary/steamapps/common/Counter-Strike Global Offensive/game/csgo/pak01_dir.vpk",
        "C:/cs2-server/game/csgo/pak01_dir.vpk"
    );

    const vdf = "C:/Program Files (x86)/Steam/steamapps/libraryfolders.vdf";
    if (!custom && fs.existsSync(vdf)) {
        try {
            const raw = fs.readFileSync(vdf, "utf8");
            for (const m of raw.matchAll(/"path"\s+"([^"]+)"/g)) {
                const lib = m[1].replace(/\\\\/g, "/");
                tries.unshift(`${lib}/steamapps/common/Counter-Strike Global Offensive/game/csgo/pak01_dir.vpk`);
            }
        } catch {}
    }
    return tries.find(p => p && fs.existsSync(p) && fs.statSync(p).isFile()) || "";
}

const S2V_CLI = findS2V();
const VPK_PATH = findVpk();
const CACHE_DIR = fs.existsSync("C:/cs2-dev/s2v/cache") ? "C:/cs2-dev/s2v/cache" : path.join(__dirname, "cache");
const GLB_DIR = path.join(CACHE_DIR, "glb");
const VPCF_DIR = path.join(CACHE_DIR, "vpcf");
const CATALOG_PATH = path.join(CACHE_DIR, "catalog.json");

fs.mkdirSync(GLB_DIR, { recursive: true });
fs.mkdirSync(VPCF_DIR, { recursive: true });

const MIME = {
    ".html": "text/html; charset=utf-8",
    ".css": "text/css; charset=utf-8",
    ".js": "application/javascript; charset=utf-8",
    ".json": "application/json; charset=utf-8",
    ".png": "image/png",
    ".ico": "image/x-icon",
    ".glb": "model/gltf-binary"
};

const WEAPONS = {
    weapon_ak47: "weapons/models/ak47/weapon_rif_ak47.vmdl",
    weapon_m4a1: "weapons/models/m4a4/weapon_rif_m4a4.vmdl",
    weapon_m4a1_silencer: "weapons/models/m4a1_silencer/weapon_rif_m4a1_silencer.vmdl",
    weapon_awp: "weapons/models/awp/weapon_snip_awp.vmdl",
    weapon_ssg08: "weapons/models/ssg08/weapon_snip_ssg08.vmdl",
    weapon_deagle: "weapons/models/deagle/weapon_pist_deagle.vmdl",
    weapon_glock: "weapons/models/glock18/weapon_pist_glock18.vmdl",
    weapon_usp_silencer: "weapons/models/usp_silencer/weapon_pist_usp_silencer.vmdl",
    weapon_hkp2000: "weapons/models/hkp2000/weapon_pist_hkp2000.vmdl",
    weapon_p250: "weapons/models/p250/weapon_pist_p250.vmdl",
    weapon_fiveseven: "weapons/models/fiveseven/weapon_pist_fiveseven.vmdl",
    weapon_tec9: "weapons/models/tec9/weapon_pist_tec9.vmdl",
    weapon_cz75a: "weapons/models/cz75a/weapon_pist_cz75a.vmdl",
    weapon_elite: "weapons/models/elite/weapon_pist_elite.vmdl",
    weapon_revolver: "weapons/models/revolver/weapon_pist_revolver.vmdl",
    weapon_famas: "weapons/models/famas/weapon_rif_famas.vmdl",
    weapon_galilar: "weapons/models/galilar/weapon_rif_galilar.vmdl",
    weapon_aug: "weapons/models/aug/weapon_rif_aug.vmdl",
    weapon_sg556: "weapons/models/sg556/weapon_rif_sg556.vmdl",
    weapon_scar20: "weapons/models/scar20/weapon_snip_scar20.vmdl",
    weapon_g3sg1: "weapons/models/g3sg1/weapon_snip_g3sg1.vmdl",
    weapon_mp9: "weapons/models/mp9/weapon_smg_mp9.vmdl",
    weapon_mac10: "weapons/models/mac10/weapon_smg_mac10.vmdl",
    weapon_mp7: "weapons/models/mp7/weapon_smg_mp7.vmdl",
    weapon_mp5sd: "weapons/models/mp5sd/weapon_smg_mp5sd.vmdl",
    weapon_ump45: "weapons/models/ump45/weapon_smg_ump45.vmdl",
    weapon_p90: "weapons/models/p90/weapon_smg_p90.vmdl",
    weapon_bizon: "weapons/models/bizon/weapon_smg_bizon.vmdl",
    weapon_nova: "weapons/models/nova/weapon_shot_nova.vmdl",
    weapon_xm1014: "weapons/models/xm1014/weapon_shot_xm1014.vmdl",
    weapon_mag7: "weapons/models/mag7/weapon_shot_mag7.vmdl",
    weapon_sawedoff: "weapons/models/sawedoff/weapon_shot_sawedoff.vmdl",
    weapon_m249: "weapons/models/m249/weapon_mach_m249.vmdl",
    weapon_negev: "weapons/models/negev/weapon_mach_negev.vmdl",
    weapon_taser: "weapons/models/taser/weapon_pist_taser.vmdl",
    weapon_c4: "weapons/models/c4/weapon_c4.vmdl",
    weapon_hegrenade: "weapons/models/grenade/hegrenade/weapon_hegrenade.vmdl",
    weapon_flashbang: "weapons/models/grenade/flashbang/weapon_flashbang.vmdl",
    weapon_smokegrenade: "weapons/models/grenade/smokegrenade/weapon_smokegrenade.vmdl",
    weapon_molotov: "weapons/models/grenade/molotov/weapon_molotov.vmdl",
    weapon_incgrenade: "weapons/models/grenade/incendiary/weapon_incendiarygrenade.vmdl",
    weapon_decoy: "weapons/models/grenade/decoy/weapon_decoy.vmdl",
    weapon_knife: "weapons/models/knife/knife_default_ct/weapon_knife_default_ct.vmdl",
    weapon_knife_t: "weapons/models/knife/knife_default_t/weapon_knife_default_t.vmdl"
};

function runS2V(args) {
    if (!S2V_CLI) return Promise.reject(new Error("Source2Viewer-CLI.exe not found"));
    if (!VPK_PATH) return Promise.reject(new Error("CS2 pak01_dir.vpk not found"));
    return new Promise((resolve, reject) => {
        execFile(S2V_CLI, args, { maxBuffer: 64 * 1024 * 1024, timeout: 60000 }, (err, stdout, stderr) => {
            if (err) reject(new Error(stderr || err.message));
            else resolve(stdout);
        });
    });
}

let catalog = null;
let catalogJob = null;

async function getCatalog() {
    if (catalog) return catalog;
    if (fs.existsSync(CATALOG_PATH)) {
        try {
            const parsed = JSON.parse(fs.readFileSync(CATALOG_PATH, "utf8"));
            if ((!VPK_PATH || parsed.vpk === VPK_PATH) && parsed.models?.length) {
                catalog = parsed;
                return catalog;
            }
        } catch {}
    }
    if (!S2V_CLI || !VPK_PATH) {
        catalog = { vpk: "", weapons: Object.values(WEAPONS), players: [], models: [], particles: [] };
        return catalog;
    }
    if (catalogJob) return catalogJob;

    catalogJob = (async () => {
        console.log("[s2v] indexing VPK:", VPK_PATH);
        const out = await runS2V(["-i", VPK_PATH, "--vpk_list"]);
        const weapons = [], players = [], models = [], particles = [];

        for (const raw of out.split(/\r?\n/)) {
            const line = raw.trim().split(/\s+/)[0];
            if (!line) continue;
            const low = line.toLowerCase();
            if (low.endsWith(".vmdl_c")) {
                const clean = line.slice(0, -2);
                if (low.startsWith("characters/models/") && !low.includes("/arms/") && !low.includes("/sleeve") && !low.includes("/glove")) {
                    players.push(clean);
                } else if (low.startsWith("agents/models/")) {
                    const mapped = "characters/" + clean.slice("agents/".length);
                    if (!players.includes(mapped)) players.push(mapped);
                } else if (low.startsWith("weapons/models/") || low.startsWith("models/weapons/")) {
                    weapons.push(clean);
                } else {
                    models.push(clean);
                }
            } else if (low.endsWith(".vpcf_c")) {
                particles.push(line.slice(0, -2));
            }
        }

        weapons.sort(); players.sort(); models.sort(); particles.sort();
        catalog = { vpk: VPK_PATH, weapons, players, models, particles };
        fs.writeFileSync(CATALOG_PATH, JSON.stringify(catalog));
        console.log(`[s2v] indexed ${weapons.length} weapons, ${players.length} players, ${models.length} models, ${particles.length} particles`);
        return catalog;
    })();

    return catalogJob;
}

const inflight = new Map();

function resolveModelPath(input, cat) {
    const clean = String(input || "").trim().replace(/^["']|["']$/g, "");
    if (!clean || clean === "player") return "agents/models/ctm_sas/ctm_sas.vmdl";
    if (WEAPONS[clean]) return WEAPONS[clean];
    if (clean.endsWith(".vmdl")) {
        if (clean.toLowerCase().startsWith("characters/models/")) {
            return "agents/models/" + clean.slice("characters/models/".length);
        }
        return clean;
    }
    const bare = clean.replace(/^weapon_/, "").toLowerCase();
    if (cat?.weapons?.length) {
        const hit = cat.weapons.find(w => {
            const l = w.toLowerCase();
            return l.includes(`/${bare}/`) && !l.includes("_mag") && !l.includes("_ag2");
        }) || cat.weapons.find(w => w.toLowerCase().includes(bare) && !w.toLowerCase().includes("_mag"));
        if (hit) return hit;
    }
    return clean;
}

async function exportGlb(input) {
    const cat = await getCatalog();
    const resolved = resolveModelPath(input, cat);
    const vpkFile = resolved.endsWith("_c") ? resolved : resolved + "_c";
    const key = crypto.createHash("sha1").update("v3:" + vpkFile.toLowerCase()).digest("hex");
    const outFile = path.join(GLB_DIR, key + ".glb");

    if (fs.existsSync(outFile) && fs.statSync(outFile).size > 0) return outFile;
    if (inflight.has(key)) return inflight.get(key);

    const job = (async () => {
        try {
            const run = async (target) => {
                await runS2V([
                    "-i", VPK_PATH,
                    "--vpk_filepath", target,
                    "-o", outFile,
                    "--gltf_export_format", "glb",
                    "--gltf_textures_adapt"
                ]);
                const phys = outFile.replace(/\.glb$/, "_physics.glb");
                if (fs.existsSync(phys)) fs.rmSync(phys, { force: true });
            };
            await run(vpkFile);
            if ((!fs.existsSync(outFile) || fs.statSync(outFile).size < 8000) && vpkFile.startsWith("agents/models/")) {
                if (fs.existsSync(outFile)) fs.rmSync(outFile, { force: true });
                await run("characters/models/" + vpkFile.slice("agents/models/".length));
            }
            if (!fs.existsSync(outFile) || fs.statSync(outFile).size === 0) {
                throw new Error("Could not export " + resolved);
            }
            return outFile;
        } finally {
            inflight.delete(key);
        }
    })();

    inflight.set(key, job);
    return job;
}

async function exportParticle(vpcfPath) {
    const clean = vpcfPath.trim().replace(/^["']|["']$/g, "");
    const vpkFile = clean.endsWith("_c") ? clean : clean + "_c";
    const key = crypto.createHash("sha1").update("v3:" + vpkFile.toLowerCase()).digest("hex");
    const outJson = path.join(VPCF_DIR, key + ".json");
    if (fs.existsSync(outJson)) return JSON.parse(fs.readFileSync(outJson, "utf8"));

    const dump = async (target) => {
        try { return await runS2V(["-i", VPK_PATH, "--vpk_filepath", target, "-o", "-", "-d"]); }
        catch { return ""; }
    };

    let text = await dump(vpkFile);
    const children = [...text.matchAll(/m_ChildRef\s*=\s*resource:"([^"]+)"/g)].map(m => m[1]);
    if (children.length && !text.includes("m_hTexture")) {
        const c = children[0].endsWith("_c") ? children[0] : children[0] + "_c";
        text += "\n" + await dump(c);
    }

    const colors = [];
    for (const m of text.matchAll(/m_(?:ConstantColor|ColorMin|ColorMax|LiteralColor)\s*=\s*\[\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)/g)) {
        const r = +m[1], g = +m[2], b = +m[3];
        if (r + g + b > 20) colors.push([r, g, b]);
    }
    const radM = text.match(/m_flConstantRadius\s*=\s*([0-9.]+)/);
    const rateM = text.match(/m_flEmitRate\s*=\s*([0-9.]+)/);

    let frames = [];
    const texMatches = [...text.matchAll(/m_hTexture\s*=\s*resource:"([^"]+\.vtex)"/g)].map(m => m[1]);
    const pickTex = texMatches.find(t => !t.includes("_mv_") && !t.includes("motionvec")) || texMatches[0];
    if (pickTex) {
        const texVpk = pickTex.endsWith("_c") ? pickTex : pickTex + "_c";
        const texKey = crypto.createHash("sha1").update(texVpk.toLowerCase()).digest("hex");
        const texDir = path.join(VPCF_DIR, texKey);
        if (!fs.existsSync(texDir)) {
            fs.mkdirSync(texDir, { recursive: true });
            try { await runS2V(["-i", VPK_PATH, "--vpk_filepath", texVpk, "-o", texDir, "-d"]); } catch {}
        }
        const pngs = [];
        const walk = (d) => {
            for (const ent of fs.readdirSync(d, { withFileTypes: true })) {
                const full = path.join(d, ent.name);
                if (ent.isDirectory()) walk(full);
                else if (ent.name.toLowerCase().endsWith(".png")) {
                    pngs.push(path.relative(VPCF_DIR, full).replace(/\\/g, "/"));
                }
            }
        };
        if (fs.existsSync(texDir)) walk(texDir);
        const seq0 = pngs.filter(p => /_seq0_\d+\.png$/i.test(p)).sort((a, b) =>
            +(a.match(/_seq0_(\d+)\.png$/i)?.[1] || 0) - +(b.match(/_seq0_(\d+)\.png$/i)?.[1] || 0)
        );
        frames = (seq0.length ? seq0 : pngs).slice(0, 16).map(rel => `/api/vpcf-files/${rel}`);
    }

    const additive = /SPRITECARD_TEXTURE_BLEND_ADD|bAdditive\s*=\s*true|m_flAddSelfAmount\s*=\s*[1-9]/i.test(text)
        || /fire|flame|spark|muzzle|flash|glow|laser|beam/i.test(clean);

    const info = {
        path: clean,
        colors: colors.length ? colors.slice(0, 6) : [[255, 160, 60], [255, 90, 20]],
        radius: radM ? Math.min(Math.max(parseFloat(radM[1]), 4), 64) : 14,
        rate: rateM ? Math.min(Math.max(parseFloat(rateM[1]), 12), 100) : 30,
        additive,
        frames,
        children: children.slice(0, 8)
    };
    fs.writeFileSync(outJson, JSON.stringify(info));
    return info;
}

function json(res, code, data) {
    res.writeHead(code, { "Content-Type": "application/json; charset=utf-8" });
    res.end(JSON.stringify(data));
}

const server = http.createServer(async (req, res) => {
    try {
        const u = new URL(req.url, `http://127.0.0.1:${PORT}`);

        if (u.pathname === "/api/status") {
            return json(res, 200, { s2v: !!S2V_CLI, vpk: !!VPK_PATH });
        }

        if (u.pathname === "/api/assets") {
            const cat = await getCatalog();
            const group = u.searchParams.get("cat") || "models";
            const q = (u.searchParams.get("q") || "").trim().toLowerCase();
            const offset = Math.max(0, Number(u.searchParams.get("offset") || 0));
            const limit = Math.min(Number(u.searchParams.get("limit") || 200), 500);

            let list = cat[group] || [];
            if (group === "weapons") list = [...Object.keys(WEAPONS), ...cat.weapons];
            const filtered = q ? list.filter(x => x.toLowerCase().includes(q)) : list;

            return json(res, 200, {
                total: filtered.length,
                offset,
                counts: {
                    weapons: Object.keys(WEAPONS).length + cat.weapons.length,
                    players: cat.players.length,
                    models: cat.models.length,
                    particles: cat.particles.length
                },
                items: filtered.slice(offset, offset + limit)
            });
        }

        if (u.pathname === "/api/glb-info") {
            const file = await exportGlb(u.searchParams.get("path") || "player");
            return json(res, 200, { url: `/api/glb-files/${path.basename(file)}` });
        }

        if (u.pathname.startsWith("/api/glb-files/")) {
            const fname = path.basename(decodeURIComponent(u.pathname.slice("/api/glb-files/".length)));
            const full = path.resolve(GLB_DIR, fname);
            if (!full.startsWith(path.resolve(GLB_DIR)) || !fs.existsSync(full)) {
                res.writeHead(404); return res.end("not found");
            }
            res.writeHead(200, {
                "Content-Type": MIME[path.extname(full).toLowerCase()] || "application/octet-stream",
                "Cache-Control": "public, max-age=86400"
            });
            return fs.createReadStream(full).pipe(res);
        }

        if (u.pathname.startsWith("/api/vpcf-files/")) {
            const rel = decodeURIComponent(u.pathname.slice("/api/vpcf-files/".length)).replace(/\.\./g, "");
            const full = path.resolve(VPCF_DIR, rel);
            if (!full.startsWith(path.resolve(VPCF_DIR)) || !fs.existsSync(full) || fs.statSync(full).isDirectory()) {
                res.writeHead(404); return res.end("not found");
            }
            res.writeHead(200, { "Content-Type": "image/png", "Cache-Control": "public, max-age=86400" });
            return fs.createReadStream(full).pipe(res);
        }

        if (u.pathname === "/api/particle") {
            const p = u.searchParams.get("path") || "";
            if (!p) return json(res, 400, { error: "missing path" });
            return json(res, 200, await exportParticle(p));
        }

        let rel = u.pathname.replace(/^\/+/, "");
        if (!rel) rel = fs.existsSync(path.join(DOCS_ROOT, "studio", "index.html")) ? "studio/index.html" : "index.html";
        else if (rel.endsWith("/")) rel += "index.html";
        const full = path.resolve(DOCS_ROOT, rel);
        if (!full.startsWith(DOCS_ROOT) || !fs.existsSync(full) || fs.statSync(full).isDirectory()) {
            res.writeHead(404);
            return res.end("not found");
        }
        res.writeHead(200, { "Content-Type": MIME[path.extname(full).toLowerCase()] || "application/octet-stream" });
        fs.createReadStream(full).pipe(res);
    } catch (err) {
        json(res, 500, { error: err.message });
    }
});

let port = PORT;
server.on("error", (err) => {
    if (err.code === "EADDRINUSE") {
        port += 1;
        server.listen(port, "127.0.0.1");
    } else {
        throw err;
    }
});

server.listen(port, "127.0.0.1", () => {
    const entry = fs.existsSync(path.join(DOCS_ROOT, "studio", "index.html")) ? "/studio/" : "/";
    const url = `http://127.0.0.1:${port}${entry}`;
    console.log(`[CSkript Nodes] ${url}`);
    if (process.env.OPEN_BROWSER === "1" && process.platform === "win32") {
        execFile("cmd", ["/c", "start", "", url], () => {});
    }
    if (S2V_CLI && VPK_PATH) {
        getCatalog().then(() => exportGlb("player")).catch(e => console.error("[s2v]", e.message));
    } else {
        console.log("[s2v] 3D preview disabled (CS2 or Source2Viewer-CLI not found) - node editor still works");
    }
});
