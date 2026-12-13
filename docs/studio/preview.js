import * as THREE from "three";
import { GLTFLoader } from "three/addons/loaders/GLTFLoader.js";
import { OrbitControls } from "three/addons/controls/OrbitControls.js";
import { RoomEnvironment } from "three/addons/environments/RoomEnvironment.js";

const COLOR_NAMES = {
    red: 0xff3b30, green: 0x34c759, blue: 0x0a84ff, yellow: 0xffd60a,
    gold: 0xffb800, cyan: 0x32d7ff, lightblue: 0x64d2ff, purple: 0xbf5af2,
    lightpurple: 0xd88cff, magenta: 0xff2d55, orange: 0xff9f0a, white: 0xffffff,
    grey: 0x8e8e93, gray: 0x8e8e93, lime: 0xa8ff35, darkred: 0x990000
};

function parseColorHex(str) {
    if (!str) return 0xff3b30;
    const s = String(str).trim().replace(/^["']|["']$/g, "").toLowerCase();
    if (COLOR_NAMES[s] !== undefined) return COLOR_NAMES[s];
    if (/^#?[0-9a-f]{6}$/i.test(s)) return parseInt(s.replace("#", ""), 16);
    const rgb = s.match(/(\d+)\s+(\d+)\s+(\d+)/);
    if (rgb) return ((+rgb[1] & 255) << 16) | ((+rgb[2] & 255) << 8) | (+rgb[3] & 255);
    return 0xff3b30;
}

function makeSpriteTexture() {
    const c = document.createElement("canvas");
    c.width = 64;
    c.height = 64;
    const ctx = c.getContext("2d");
    const g = ctx.createRadialGradient(32, 32, 0, 32, 32, 32);
    g.addColorStop(0, "rgba(255,255,255,1)");
    g.addColorStop(0.35, "rgba(255,255,255,0.85)");
    g.addColorStop(0.7, "rgba(255,255,255,0.25)");
    g.addColorStop(1, "rgba(255,255,255,0)");
    ctx.fillStyle = g;
    ctx.fillRect(0, 0, 64, 64);
    const tex = new THREE.CanvasTexture(c);
    tex.needsUpdate = true;
    return tex;
}

const panel = document.getElementById("previewPanel");
const stage = document.getElementById("previewStage");
const titleEl = document.getElementById("previewTitle");
const statusEl = document.getElementById("previewStatus");
const closeBtn = document.getElementById("previewClose");

const assetModal = document.getElementById("assetModal");
const assetSearch = document.getElementById("assetSearch");
const assetList = document.getElementById("assetList");
const assetTabs = document.getElementById("assetTabs");
const assetClose = document.getElementById("assetClose");

let renderer, scene, camera, controls, loader, spriteTex;
let rootGroup = null;
let currentModelPath = null;
let glowMeshGroup = null;
let particleSystem = null;
let particleState = null;
let activeNodeId = null;
let assetCallback = null;
let assetCat = "models";
let assetOffset = 0;
let assetTotal = 0;
let assetLoading = false;
let inited = false;

for (const ev of ["wheel", "mousedown", "contextmenu"]) {
    panel.addEventListener(ev, e => e.stopPropagation());
    assetModal.addEventListener(ev, e => e.stopPropagation());
}

function initThree() {
    if (inited) return;
    inited = true;

    const w = stage.clientWidth || 318;
    const h = stage.clientHeight || 230;

    renderer = new THREE.WebGLRenderer({ antialias: true });
    renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    renderer.setSize(w, h);
    renderer.outputColorSpace = THREE.SRGBColorSpace;
    renderer.toneMapping = THREE.ACESFilmicToneMapping;
    renderer.toneMappingExposure = 1.0;
    stage.appendChild(renderer.domElement);

    scene = new THREE.Scene();
    scene.background = new THREE.Color(0x181a1d);

    const pmrem = new THREE.PMREMGenerator(renderer);
    scene.environment = pmrem.fromScene(new RoomEnvironment(), 0.04).texture;

    camera = new THREE.PerspectiveCamera(45, w / h, 0.05, 2000);
    camera.position.set(1.8, 1.4, 2.4);

    controls = new OrbitControls(camera, renderer.domElement);
    controls.enableDamping = true;
    controls.target.set(0, 0.8, 0);

    scene.add(new THREE.AmbientLight(0xffffff, 0.25));
    const key = new THREE.DirectionalLight(0xfff8ee, 1.15);
    key.position.set(4, 6, 5);
    scene.add(key);
    const fill = new THREE.DirectionalLight(0xaec8f0, 0.45);
    fill.position.set(-4, 3, -3);
    scene.add(fill);

    scene.add(new THREE.GridHelper(6, 12, 0x3a3d42, 0x26282c));
    scene.add(new THREE.AxesHelper(0.5));

    loader = new GLTFLoader();
    spriteTex = makeSpriteTexture();

    const clock = new THREE.Clock();
    function tick() {
        requestAnimationFrame(tick);
        const dt = Math.min(clock.getDelta(), 0.05);
        controls.update();
        if (particleSystem && particleState) updateParticles(dt);
        renderer.render(scene, camera);
    }
    tick();
}

function clearSceneContent() {
    if (rootGroup) { scene.remove(rootGroup); rootGroup = null; }
    if (glowMeshGroup) { scene.remove(glowMeshGroup); glowMeshGroup = null; }
    if (particleSystem) { scene.remove(particleSystem); particleSystem = null; particleState = null; }
}

function frameObject(obj) {
    obj.updateMatrixWorld(true);
    const box = new THREE.Box3();
    obj.traverse((child) => {
        if (child.isMesh && child.visible) box.expandByObject(child);
    });
    if (box.isEmpty()) box.setFromObject(obj);

    const size = box.getSize(new THREE.Vector3());
    const maxDim = Math.max(size.x, size.y, size.z, 0.01);
    const scale = 1.65 / maxDim;
    obj.scale.setScalar(scale);
    obj.updateMatrixWorld(true);

    const box2 = new THREE.Box3();
    obj.traverse((child) => {
        if (child.isMesh && child.visible) box2.expandByObject(child);
    });
    if (box2.isEmpty()) box2.setFromObject(obj);

    const c2 = box2.getCenter(new THREE.Vector3());
    obj.position.x -= c2.x;
    obj.position.z -= c2.z;
    obj.position.y -= box2.min.y;

    const h = Math.max(box2.max.y - box2.min.y, 0.4);
    controls.target.set(0, h * 0.5, 0);
    camera.position.set(1.6, h * 0.65 + 0.35, 2.1);
    controls.update();
}

function buildFallbackModel(target) {
    const low = target.toLowerCase();
    const g = new THREE.Group();
    const mk = (geo, col, x, y, z, rx = 0, ry = 0, rz = 0) => {
        const mat = new THREE.MeshStandardMaterial({ color: col, roughness: 0.65, metalness: 0.15 });
        mat.userData.origColor = mat.color.clone();
        mat.userData.origOpacity = 1;
        mat.userData.origTransparent = false;
        const m = new THREE.Mesh(geo, mat);
        m.position.set(x, y, z);
        m.rotation.set(rx, ry, rz);
        g.add(m);
    };
    if (low === "player" || low.includes("characters/") || low.includes("agents/") || low.includes("ctm_") || low.includes("tm_")) {
        const body = low.includes("tm_") ? 0x5c5346 : 0x3f4c5c;
        mk(new THREE.BoxGeometry(0.18, 0.72, 0.2), 0x2c3036, -0.13, 0.36, 0);
        mk(new THREE.BoxGeometry(0.18, 0.72, 0.2), 0x2c3036, 0.13, 0.36, 0);
        mk(new THREE.BoxGeometry(0.46, 0.62, 0.26), body, 0, 1.03, 0);
        mk(new THREE.BoxGeometry(0.15, 0.58, 0.16), body, -0.32, 1.02, 0);
        mk(new THREE.BoxGeometry(0.15, 0.58, 0.16), body, 0.32, 1.02, 0);
        mk(new THREE.SphereGeometry(0.14, 14, 12), 0x7a7672, 0, 1.48, 0);
    } else if (low.includes("weapon_") || low.includes("weapons/")) {
        mk(new THREE.BoxGeometry(0.95, 0.12, 0.08), 0x3b3f45, 0, 0.2, 0);
        mk(new THREE.CylinderGeometry(0.022, 0.022, 0.55, 10), 0x2a2d32, 0.62, 0.22, 0, 0, 0, Math.PI / 2);
        mk(new THREE.BoxGeometry(0.12, 0.26, 0.06), 0x2f2a24, -0.1, 0.04, 0, 0, 0, -0.25);
        mk(new THREE.BoxGeometry(0.1, 0.22, 0.06), 0x26292e, 0.18, 0.03, 0, 0, 0, 0.18);
    } else {
        mk(new THREE.BoxGeometry(1, 1, 1), 0x6b6f75, 0, 0.5, 0);
    }
    return g;
}

function pickEmbeddedKey(target) {
    const low = target.toLowerCase();
    if (low.includes("knife")) return "knife";
    if (low.includes("weapon_") || low.includes("weapons/")) return "ak47";
    if (low === "player" || low.includes("characters/") || low.includes("agents/") || low.includes("ctm_") || low.includes("tm_")) return "player";
    return "fence";
}

function parseEmbeddedGlb(b64) {
    const bin = atob(b64);
    const buf = new Uint8Array(bin.length);
    for (let i = 0; i < bin.length; i++) buf[i] = bin.charCodeAt(i);
    return new Promise((resolve, reject) => loader.parse(buf.buffer, "", resolve, reject));
}

function mountGltfScene(gltf, target) {
    clearSceneContent();
    rootGroup = new THREE.Group();
    const inner = gltf.scene;
    inner.traverse((obj) => {
        const low = (obj.name || "").toLowerCase();
        if (low.includes("firstperson") || low.includes("physics_") || low.includes("hitbox")) {
            obj.visible = false;
            return;
        }
        if (obj.isMesh) {
            obj.frustumCulled = false;
            if (obj.material) {
                const mats = Array.isArray(obj.material) ? obj.material : [obj.material];
                mats.forEach(m => {
                    m.side = THREE.DoubleSide;
                    if (m.normalScale) m.normalScale.y = -Math.abs(m.normalScale.y);
                    if (m.envMapIntensity !== undefined) m.envMapIntensity = 0.85;
                    m.userData.origColor = m.color ? m.color.clone() : new THREE.Color(0xffffff);
                    m.userData.origOpacity = m.opacity ?? 1;
                    m.userData.origTransparent = !!m.transparent;
                    m.needsUpdate = true;
                });
            }
        }
    });
    frameObject(inner);
    rootGroup.add(inner);
    scene.add(rootGroup);
    statusEl.textContent = target === "player" ? "ctm_sas.vmdl" : target.split("/").pop();
}

async function loadModel(modelPath) {
    initThree();
    const target = (modelPath || "player").trim().replace(/^["']|["']$/g, "") || "player";
    if (currentModelPath === target && rootGroup) return;
    currentModelPath = target;
    statusEl.textContent = "Loading...";

    try {
        const infoRes = await fetch(`/api/glb-info?path=${encodeURIComponent(target)}`);
        if (!infoRes.ok) throw new Error();
        const info = await infoRes.json();
        if (info.error) throw new Error(info.error);
        const gltf = await loader.loadAsync(info.url);
        if (currentModelPath !== target) return;
        mountGltfScene(gltf, target);
    } catch {
        if (currentModelPath !== target) return;
        const emb = window.CSK_MODELS?.[pickEmbeddedKey(target)];
        if (emb) {
            try {
                const gltf = await parseEmbeddedGlb(emb);
                if (currentModelPath !== target) return;
                mountGltfScene(gltf, target);
                return;
            } catch {}
        }
        clearSceneContent();
        rootGroup = new THREE.Group();
        const inner = buildFallbackModel(target);
        frameObject(inner);
        rootGroup.add(inner);
        scene.add(rootGroup);
        statusEl.textContent = target === "player" ? "player" : target.split("/").pop();
    }
}

async function loadParticle(vpcfPath) {
    initThree();
    const target = vpcfPath.trim().replace(/^["']|["']$/g, "");
    currentModelPath = "particle:" + target;
    statusEl.textContent = "Loading...";

    let info = null;
    try {
        const res = await fetch(`/api/particle?path=${encodeURIComponent(target)}`);
        if (res.ok) {
            const parsed = await res.json();
            if (!parsed.error) info = parsed;
        }
    } catch {}
    if (currentModelPath !== "particle:" + target) return;

    const low = target.toLowerCase();
    if (!info) {
        const col = low.includes("smoke") ? [[180, 185, 190]] : low.includes("blood") ? [[180, 25, 25]] : low.includes("water") || low.includes("blue") ? [[80, 170, 255]] : [[255, 150, 45], [255, 80, 20]];
        info = { colors: col, radius: 14, rate: 28, additive: !low.includes("smoke"), frames: [] };
    }

    const texLoader = new THREE.TextureLoader();
    const frameTextures = [];
    for (const url of (info.frames || []).slice(0, 16)) {
        try {
            const t = await texLoader.loadAsync(url);
            t.colorSpace = THREE.SRGBColorSpace;
            frameTextures.push(t);
        } catch {}
    }
    if (currentModelPath !== "particle:" + target) return;
    if (!frameTextures.length) frameTextures.push(spriteTex);

    clearSceneContent();
    const group = new THREE.Group();
    const count = Math.min(Math.max(Math.round(info.rate * 1.2), 18), 48);
    const baseSize = Math.min(Math.max(info.radius / 20, 0.35), 1.2);
    const sprites = [];

    for (let i = 0; i < count; i++) {
        const c = info.colors[i % info.colors.length] || [255, 150, 50];
        const mat = new THREE.SpriteMaterial({
            map: frameTextures[0],
            color: new THREE.Color(c[0] / 255, c[1] / 255, c[2] / 255),
            transparent: true,
            opacity: info.additive ? 0.65 : 0.75,
            blending: info.additive ? THREE.AdditiveBlending : THREE.NormalBlending,
            depthWrite: false
        });
        const sp = new THREE.Sprite(mat);
        const age = Math.random();
        const vel = [(Math.random() - 0.5) * 0.55, 0.45 + Math.random() * 0.9, (Math.random() - 0.5) * 0.55];
        sp.position.set(vel[0] * age, vel[1] * age, vel[2] * age);
        sp.scale.setScalar(baseSize * (0.6 + age * 0.7));
        group.add(sp);
        sprites.push({ sp, mat, age, speed: 0.55 + Math.random() * 0.45, vel, baseSize });
    }

    particleSystem = group;
    particleState = { sprites, frameTextures, maxOpacity: info.additive ? 0.7 : 0.8 };
    scene.add(particleSystem);
    controls.target.set(0, 0.65, 0);
    camera.position.set(1.7, 1.1, 2.0);
    controls.update();
    statusEl.textContent = target.split("/").pop();
}

function updateParticles(dt) {
    const { sprites, frameTextures, maxOpacity } = particleState;
    for (const p of sprites) {
        p.age += dt * p.speed;
        if (p.age >= 1) {
            p.age = 0;
            p.sp.position.set((Math.random() - 0.5) * 0.12, 0.04, (Math.random() - 0.5) * 0.12);
        } else {
            p.sp.position.x += p.vel[0] * dt;
            p.sp.position.y += p.vel[1] * dt;
            p.sp.position.z += p.vel[2] * dt;
        }
        const fi = Math.min(frameTextures.length - 1, Math.floor(p.age * frameTextures.length));
        if (p.mat.map !== frameTextures[fi]) p.mat.map = frameTextures[fi];
        const fade = p.age < 0.15 ? p.age / 0.15 : (1 - p.age) / 0.85;
        p.mat.opacity = Math.max(0, fade * maxOpacity);
        p.sp.scale.setScalar(p.baseSize * (0.65 + p.age * 0.65));
    }
}

function resetModelEffects() {
    if (!rootGroup) return;
    rootGroup.rotation.set(0, 0, 0);
    rootGroup.scale.setScalar(1);
    rootGroup.traverse((obj) => {
        if (obj.isMesh && obj.material) {
            const mats = Array.isArray(obj.material) ? obj.material : [obj.material];
            mats.forEach(m => {
                if (m.userData.origColor && m.color) m.color.copy(m.userData.origColor);
                m.opacity = m.userData.origOpacity ?? 1;
                m.transparent = !!m.userData.origTransparent;
                if (m.emissive) m.emissive.setHex(0x000000);
                m.needsUpdate = true;
            });
        }
    });
    if (glowMeshGroup) { scene.remove(glowMeshGroup); glowMeshGroup = null; }
}

function applyEffects(fx) {
    if (!rootGroup) return;
    resetModelEffects();

    if (fx.rot) {
        const d2r = Math.PI / 180;
        rootGroup.rotation.set((fx.rot[0] || 0) * d2r, (fx.rot[1] || 0) * d2r, (fx.rot[2] || 0) * d2r, "YXZ");
    }
    if (fx.scale && Number.isFinite(fx.scale) && fx.scale > 0) {
        rootGroup.scale.setScalar(Math.min(Math.max(fx.scale, 0.1), 5));
    }
    if (fx.tint || fx.alpha !== undefined) {
        const tintColor = fx.tint ? new THREE.Color(fx.tint[0] / 255, fx.tint[1] / 255, fx.tint[2] / 255) : null;
        const alpha = fx.alpha !== undefined ? Math.min(Math.max(fx.alpha, 0), 1) : 1;
        rootGroup.traverse((obj) => {
            if (obj.isMesh && obj.material) {
                const mats = Array.isArray(obj.material) ? obj.material : [obj.material];
                mats.forEach(m => {
                    if (tintColor && m.color) m.color.copy(tintColor);
                    if (alpha < 0.99) {
                        m.transparent = true;
                        m.opacity = alpha;
                    }
                    m.needsUpdate = true;
                });
            }
        });
    }
    if (fx.glowColor !== undefined) {
        const hex = parseColorHex(fx.glowColor);
        const c = new THREE.Color(hex);
        rootGroup.traverse((obj) => {
            if (obj.isMesh && obj.material) {
                const mats = Array.isArray(obj.material) ? obj.material : [obj.material];
                mats.forEach(m => {
                    if (m.emissive) {
                        m.emissive.copy(c);
                        m.emissiveIntensity = 0.55;
                    }
                });
            }
        });
        glowMeshGroup = rootGroup.clone();
        glowMeshGroup.traverse((obj) => {
            if (obj.isMesh) {
                obj.material = new THREE.MeshBasicMaterial({
                    color: hex,
                    side: THREE.BackSide,
                    transparent: true,
                    opacity: 0.45
                });
            }
        });
        glowMeshGroup.scale.multiplyScalar(1.03);
        scene.add(glowMeshGroup);
    }
}

function parseAngleExpr(str) {
    const m = String(str || "").match(/angle\s*\(\s*([^,]+),\s*([^,]+),\s*([^)]+)\)/i);
    if (m) return [parseFloat(m[1]) || 0, parseFloat(m[2]) || 0, parseFloat(m[3]) || 0];
    return null;
}

async function previewNode(node, getVal, targetModel) {
    if (!node) return;
    activeNodeId = node.id;
    panel.hidden = false;
    titleEl.textContent = `Preview: ${node.def.title}`;

    const type = node.type;
    if (type === "act_spawn") {
        const p = getVal(node, "path", "").replace(/^["']|["']$/g, "");
        if (node.fields.kind === "particle" || p.endsWith(".vpcf")) {
            await loadParticle(p || "particles/explosions_fx/explosion_hegrenade_brief.vpcf");
            return;
        }
        await loadModel(p || "models/props/de_nuke/hr_nuke/chainlink_fence_001/chainlink_fence_001_128_capped.vmdl");
        resetModelEffects();
        return;
    }

    if (type === "act_give") {
        await loadModel(getVal(node, "item", "weapon_ak47"));
        resetModelEffects();
        return;
    }

    if (type === "act_precache") {
        const p = getVal(node, "path", "").replace(/^["']|["']$/g, "");
        if (p.endsWith(".vpcf")) { await loadParticle(p); return; }
        await loadModel(p || "player");
        resetModelEffects();
        return;
    }

    if (type === "act_set_prop" && node.fields.prop === "model") {
        await loadModel(getVal(node, "val", "player"));
        resetModelEffects();
        return;
    }

    await loadModel(targetModel || "player");

    if (type === "act_color") {
        const aVal = parseFloat(getVal(node, "a", "255"));
        applyEffects({
            tint: [
                parseFloat(getVal(node, "r", "255")) || 0,
                parseFloat(getVal(node, "g", "255")) || 0,
                parseFloat(getVal(node, "b", "255")) || 0
            ],
            alpha: (Number.isFinite(aVal) ? aVal : 255) / 255
        });
    } else if (type === "act_glow") {
        applyEffects({ glowColor: node.fields.color || "red" });
    } else if (type === "act_vis") {
        applyEffects({ alpha: node.fields.act === "hide" ? 0.18 : 1 });
    } else if (type === "act_scale") {
        applyEffects({ scale: parseFloat(getVal(node, "val", "1")) || 1 });
    } else if (type === "pure_ang") {
        applyEffects({
            rot: [
                parseFloat(getVal(node, "p", "0")) || 0,
                parseFloat(getVal(node, "y", "0")) || 0,
                parseFloat(getVal(node, "r", "0")) || 0
            ]
        });
    } else if (type === "act_teleport") {
        applyEffects({ rot: parseAngleExpr(getVal(node, "ang", "")) || [0, 0, 0] });
    } else if (type === "act_set_prop") {
        const prop = node.fields.prop;
        const v = getVal(node, "val", "");
        if (prop === "rotation" || prop === "eye angles") applyEffects({ rot: parseAngleExpr(v) || [0, parseFloat(v) || 0, 0] });
        else if (prop === "scale") applyEffects({ scale: parseFloat(v) || 1 });
        else resetModelEffects();
    }
}

closeBtn.addEventListener("click", () => {
    panel.hidden = true;
    activeNodeId = null;
    document.querySelectorAll(".eye-btn.active").forEach(b => b.classList.remove("active"));
});

const FALLBACK_ASSETS = {
    weapons: [
        "weapon_ak47", "weapon_m4a1", "weapon_m4a1_silencer", "weapon_awp", "weapon_ssg08",
        "weapon_deagle", "weapon_glock", "weapon_usp_silencer", "weapon_hkp2000", "weapon_p250",
        "weapon_fiveseven", "weapon_tec9", "weapon_cz75a", "weapon_elite", "weapon_revolver",
        "weapon_famas", "weapon_galilar", "weapon_aug", "weapon_sg556", "weapon_scar20", "weapon_g3sg1",
        "weapon_mp9", "weapon_mac10", "weapon_mp7", "weapon_mp5sd", "weapon_ump45", "weapon_p90", "weapon_bizon",
        "weapon_nova", "weapon_xm1014", "weapon_mag7", "weapon_sawedoff", "weapon_m249", "weapon_negev",
        "weapon_taser", "weapon_c4", "weapon_hegrenade", "weapon_flashbang", "weapon_smokegrenade",
        "weapon_molotov", "weapon_incgrenade", "weapon_decoy", "weapon_knife", "weapon_knife_t"
    ],
    players: [
        "characters/models/ctm_sas/ctm_sas.vmdl",
        "characters/models/tm_phoenix/tm_phoenix.vmdl",
        "characters/models/ctm_fbi/ctm_fbi.vmdl",
        "characters/models/ctm_gign/ctm_gign.vmdl",
        "characters/models/ctm_st6/ctm_st6.vmdl",
        "characters/models/tm_leet/tm_leet_variantb.vmdl",
        "characters/models/tm_balkan/tm_balkan_variantf.vmdl"
    ],
    models: [
        "models/props/de_nuke/hr_nuke/chainlink_fence_001/chainlink_fence_001_128_capped.vmdl",
        "models/props/de_dust/hr_dust/dust_crates/dust_crate_style_01_64x64x64.vmdl",
        "models/props/cs_office/vending_machine.vmdl",
        "models/props_c17/oildrum001_explosive.vmdl",
        "models/chicken/chicken.vmdl"
    ],
    particles: [
        "particles/explosions_fx/explosion_hegrenade_brief.vpcf",
        "particles/burning_fx/barrel_burning_engine_fire.vpcf",
        "particles/weapons/cs_weapon_fx/weapon_muzzle_flash_assaultrifle.vpcf",
        "particles/impact_fx/impact_metal.vpcf"
    ]
};

async function loadAssetList(append = false) {
    if (assetLoading) return;
    if (!append) {
        assetOffset = 0;
        assetList.innerHTML = "";
        assetList.scrollTop = 0;
    }
    assetLoading = true;
    try {
        const q = assetSearch.value.trim();
        let data;
        try {
            const res = await fetch(`/api/assets?cat=${encodeURIComponent(assetCat)}&q=${encodeURIComponent(q)}&offset=${assetOffset}&limit=200`);
            if (!res.ok) throw new Error();
            data = await res.json();
        } catch {
            const src = window.CSK_CATALOG || FALLBACK_ASSETS;
            const raw = assetCat === "weapons" && window.CSK_CATALOG
                ? [...FALLBACK_ASSETS.weapons, ...(src.weapons || [])]
                : (src[assetCat] || []);
            const list = q ? raw.filter(x => x.toLowerCase().includes(q.toLowerCase())) : raw;
            data = {
                total: list.length,
                counts: {
                    weapons: (window.CSK_CATALOG ? FALLBACK_ASSETS.weapons.length : 0) + (src.weapons || []).length,
                    players: (src.players || []).length,
                    models: (src.models || []).length,
                    particles: (src.particles || []).length
                },
                items: list.slice(assetOffset, assetOffset + 200)
            };
        }

        assetTotal = data.total || 0;
        if (data.counts) {
            assetTabs.querySelectorAll("button").forEach(btn => {
                const c = btn.dataset.cat;
                if (data.counts[c] !== undefined) {
                    btn.textContent = `${c[0].toUpperCase() + c.slice(1)} (${data.counts[c]})`;
                }
            });
        }

        const oldMore = assetList.querySelector(".asset-more");
        if (oldMore) oldMore.remove();

        for (const item of data.items || []) {
            const row = document.createElement("div");
            row.className = "asset-row";
            row.textContent = item;
            row.addEventListener("click", () => {
                assetList.querySelectorAll(".asset-row.picked").forEach(r => r.classList.remove("picked"));
                row.classList.add("picked");
                if (assetCallback) assetCallback(item);
                panel.hidden = false;
                titleEl.textContent = "Preview";
                if (assetCat === "particles") loadParticle(item);
                else loadModel(item);
            });
            row.addEventListener("dblclick", () => {
                if (assetCallback) assetCallback(item);
                assetModal.hidden = true;
            });
            assetList.appendChild(row);
        }

        assetOffset += (data.items || []).length;
        if (assetOffset < assetTotal) {
            const more = document.createElement("div");
            more.className = "asset-more asset-row";
            more.style.color = "#888";
            more.textContent = `Showing ${assetOffset} / ${assetTotal} - scroll for more`;
            more.addEventListener("click", () => loadAssetList(true));
            assetList.appendChild(more);
        }
    } finally {
        assetLoading = false;
    }
}

assetList.addEventListener("scroll", () => {
    if (assetOffset < assetTotal && assetList.scrollTop + assetList.clientHeight >= assetList.scrollHeight - 40) {
        loadAssetList(true);
    }
});

assetTabs.addEventListener("click", (e) => {
    const btn = e.target.closest("button[data-cat]");
    if (!btn) return;
    assetCat = btn.dataset.cat;
    assetTabs.querySelectorAll("button").forEach(b => b.classList.toggle("active", b === btn));
    loadAssetList(false);
});

assetSearch.addEventListener("input", () => loadAssetList(false));
assetSearch.addEventListener("keydown", (e) => { if (e.key === "Escape") assetModal.hidden = true; });
assetClose.addEventListener("click", () => { assetModal.hidden = true; });

window.CSK_PREVIEW = {
    previewNode,
    getActiveNodeId: () => activeNodeId,
    openAssetPicker(defaultCat, onPick) {
        assetCat = defaultCat || "models";
        assetCallback = onPick;
        assetModal.hidden = false;
        assetTabs.querySelectorAll("button").forEach(b => b.classList.toggle("active", b.dataset.cat === assetCat));
        assetSearch.value = "";
        assetSearch.focus();
        loadAssetList(false);
    }
};
