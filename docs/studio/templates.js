window.CSK_TEMPLATES = {
    lifesteal(api) {
        const { addNode, connect } = api;
        const seq = (start, pin, list) => {
            let p = start, pp = pin;
            for (const n of list) {
                connect(p.id, pp, n.id, "exec", true);
                p = n; pp = "exec";
            }
            return p;
        };
        const setV = (x, y, v, val) => addNode("act_set_var", x, y, { var: v }, val !== undefined ? { val } : {});
        const getV = (x, y, v) => addNode("pure_var", x, y, { var: v });
        const setPV = (x, y, name, val) => addNode("act_set_pvar", x, y, { name }, val !== undefined ? { val } : {});
        const getPV = (x, y, name) => addNode("pure_pvar", x, y, { name });
        const delPV = (x, y, name) => addNode("act_del_pvar", x, y, { name });
        const cmp = (x, y, op, b) => addNode("pure_compare", x, y, { op }, b !== undefined ? { b } : {});
        const pred = (x, y, p) => addNode("pure_pred", x, y, { pred: p });
        const prop = (x, y, p) => addNode("pure_prop", x, y, { prop: p });
        const br = (x, y) => addNode("flow_branch", x, y);
        const stop = (x, y) => addNode("flow_ctrl", x, y, { kind: "stop" });
        const cont = (x, y) => addNode("flow_ctrl", x, y, { kind: "continue" });
        const chat = (x, y, msg, target = "sender") => addNode("act_send", x, y, { mode: "chat" }, { msg, target });
        const adminGate = (cmd, x, y) => {
            const p = addNode("pure_perm", x, y + 110, {}, { perm: '"@css/generic"' });
            const b = br(x + 220, y);
            const st = stop(x + 440, y + 90);
            connect(cmd.id, "sender", p.id, "subj", true);
            connect(cmd.id, "exec", b.id, "exec", true);
            connect(p.id, "out", b.id, "cond", true);
            connect(b.id, "false", st.id, "exec", true);
            return b;
        };

        const y0 = 40;
        const ld = addNode("event_listener", 40, y0, { listener: "on load" });
        const maxInt = addNode("pure_server", 260, y0 + 110, { info: "max int" });
        const sMax = setV(260, y0, "{maxhealth}");
        connect(maxInt.id, "out", sMax.id, "val", true);
        seq(ld, "exec", [
            sMax,
            setV(500, y0, "{healthdrain}", "1"),
            setV(740, y0, "{keephealth}", "0"),
            setV(980, y0, "{hud_attacker}", "0"),
            setV(1220, y0, "{hud_victim}", "0"),
            setV(1460, y0, "{multiplier}", "1")
        ]);

        const y1 = 260;
        const hurt = addNode("event_game", 40, y1, { phase: "on", event: "player hurt" });
        const atkValid = pred(260, y1 + 140, "is valid");
        const atkTgt = getPV(260, y1 + 230, "targeted");
        const tgtSet = pred(460, y1 + 230, "is set");
        const bothOk = addNode("pure_logic", 660, y1 + 160, { op: "and" });
        const bOk = br(860, y1);
        connect(hurt.id, "exec", bOk.id, "exec", true);
        connect(hurt.id, "attacker", atkValid.id, "subj", true);
        connect(hurt.id, "attacker", atkTgt.id, "player", true);
        connect(atkTgt.id, "out", tgtSet.id, "subj", true);
        connect(atkValid.id, "out", bothOk.id, "a", true);
        connect(tgtSet.id, "out", bothOk.id, "b", true);
        connect(bothOk.id, "out", bOk.id, "cond", true);

        const vTeam = prop(860, y1 + 150, "team");
        const aTeam = prop(860, y1 + 240, "team");
        const diffTeam = cmp(1060, y1 + 180, "!=");
        const bTeam = br(1260, y1);
        connect(hurt.id, "victim", vTeam.id, "target", true);
        connect(hurt.id, "attacker", aTeam.id, "target", true);
        connect(vTeam.id, "out", diffTeam.id, "a", true);
        connect(aTeam.id, "out", diffTeam.id, "b", true);
        connect(bOk.id, "true", bTeam.id, "exec", true);
        connect(diffTeam.id, "out", bTeam.id, "cond", true);

        const dmgF = addNode("pure_event_field", 1260, y1 + 150, { key: "dmg health" });
        const multV = getV(1260, y1 + 240, "{multiplier}");
        const mulD = addNode("pure_math", 1460, y1 + 170, { op: "*" });
        const rndD = addNode("pure_round", 1660, y1 + 170, { fn: "round" });
        const setDmg = setV(1860, y1, "{_dmg}");
        connect(dmgF.id, "out", mulD.id, "a", true);
        connect(multV.id, "out", mulD.id, "b", true);
        connect(mulD.id, "out", rndD.id, "v", true);
        connect(rndD.id, "out", setDmg.id, "val", true);

        const curHp = prop(1860, y1 + 150, "health");
        const addHp = addNode("pure_math", 2060, y1 + 150, { op: "+" });
        const maxV = getV(2060, y1 + 250, "{maxhealth}");
        const clampHp = addNode("pure_clamp", 2260, y1 + 160, {}, { min: "1" });
        const setHp = addNode("act_set_prop", 2480, y1, { prop: "health" });
        connect(hurt.id, "attacker", curHp.id, "target", true);
        connect(curHp.id, "out", addHp.id, "a", true);
        connect(setDmg.id, "out", addHp.id, "b", true);
        connect(addHp.id, "out", clampHp.id, "v", true);
        connect(maxV.id, "out", clampHp.id, "max", true);
        connect(hurt.id, "attacker", setHp.id, "target", true);
        connect(clampHp.id, "out", setHp.id, "val", true);

        const hudAV = getV(2480, y1 + 150, "{hud_attacker}");
        const hudACmp = cmp(2680, y1 + 150, "=", "1");
        const bHudA = br(2880, y1);
        const setTmrA = setPV(3120, y1 - 36, "msgtimer", "1");
        const setMsgA = setPV(3360, y1 - 36, "dmgmsg", '"<font size=\'32\' color=\'#fc4040\'>[LifeSteal]</font><br><font size=\'28\'><font color=\'#b82000\'>+%{_dmg}%</font> <font color=\'#dadada\'>HP Gained</font></font>"');
        connect(hudAV.id, "out", hudACmp.id, "a", true);
        connect(hudACmp.id, "out", bHudA.id, "cond", true);
        connect(hurt.id, "attacker", setTmrA.id, "player", true);
        connect(hurt.id, "attacker", setMsgA.id, "player", true);
        seq(bHudA, "true", [setTmrA, setMsgA]);

        const hudVV = getV(2880, y1 + 150, "{hud_victim}");
        const hudVCmp = cmp(3080, y1 + 150, "=", "1");
        const bHudV = br(3300, y1 + 110);
        const setTmrV = setPV(3540, y1 + 110, "msgtimer", "1");
        const setMsgV = setPV(3780, y1 + 110, "dmgmsg", '"<font size=\'32\' color=\'#fc4040\'>[LifeSteal]</font><br><font size=\'28\'><font color=\'#b82000\'>-%dmg health%</font> <font color=\'#dadada\'>HP Lost</font></font>"');
        connect(hudVV.id, "out", hudVCmp.id, "a", true);
        connect(hudVCmp.id, "out", bHudV.id, "cond", true);
        connect(hurt.id, "victim", setTmrV.id, "player", true);
        connect(hurt.id, "victim", setMsgV.id, "player", true);
        seq(bHudV, "true", [setTmrV, setMsgV]);

        seq(bTeam, "true", [setDmg, setHp, bHudA]);
        connect(bHudA.id, "next", bHudV.id, "exec", true);

        const y2 = 600;
        const tick = addNode("event_listener", 40, y2, { listener: "every tick" });
        const tLp = addNode("flow_loop_players", 280, y2, { scope: "alive players" });
        const tVal = getPV(520, y2 + 120, "msgtimer");
        const tGt = cmp(720, y2 + 120, ">", "0");
        const bTick = br(920, y2);
        const tInt = addNode("pure_server", 920, y2 + 130, { info: "tick interval" });
        const tSub = addNode("pure_math", 1140, y2 + 110, { op: "-" });
        const tSet = setPV(1360, y2, "msgtimer");
        const tMsg = getPV(1360, y2 + 130, "dmgmsg");
        const tSend = addNode("act_send", 1600, y2, { mode: "center html" });
        connect(tick.id, "exec", tLp.id, "exec", true);
        connect(tLp.id, "body", bTick.id, "exec", true);
        connect(tLp.id, "lp", tVal.id, "player", true);
        connect(tVal.id, "out", tGt.id, "a", true);
        connect(tGt.id, "out", bTick.id, "cond", true);
        connect(tVal.id, "out", tSub.id, "a", true);
        connect(tInt.id, "out", tSub.id, "b", true);
        connect(tLp.id, "lp", tSet.id, "player", true);
        connect(tSub.id, "out", tSet.id, "val", true);
        connect(tLp.id, "lp", tMsg.id, "player", true);
        connect(tMsg.id, "out", tSend.id, "msg", true);
        connect(tLp.id, "lp", tSend.id, "target", true);
        seq(bTick, "true", [tSet, tSend]);

        const y3 = 860;
        const drainEv = addNode("event_every", 40, y3, { sec: "1" });
        const drV = getV(240, y3 + 110, "{healthdrain}");
        const drGt = cmp(440, y3 + 110, ">", "0");
        const bDr = br(640, y3);
        const dLp = addNode("flow_loop_players", 880, y3, { scope: "alive players" });
        const dTgt = getPV(1120, y3 + 120, "targeted");
        const dSet = pred(1320, y3 + 120, "is set");
        const bDTgt = br(1520, y3);
        const dHp = prop(1520, y3 + 130, "health");
        const dSub = addNode("pure_math", 1720, y3 + 130, { op: "-" });
        const dSetH = setV(1940, y3, "{_h}");
        const dApply = addNode("act_set_prop", 2180, y3, { prop: "health" });
        const dDieCmp = cmp(2180, y3 + 130, "<=", "0");
        const bDie = br(2420, y3);
        const dKill = addNode("act_player", 2660, y3, { act: "commit suicide" });
        connect(drainEv.id, "exec", bDr.id, "exec", true);
        connect(drV.id, "out", drGt.id, "a", true);
        connect(drGt.id, "out", bDr.id, "cond", true);
        connect(bDr.id, "true", dLp.id, "exec", true);
        connect(dLp.id, "body", bDTgt.id, "exec", true);
        connect(dLp.id, "lp", dTgt.id, "player", true);
        connect(dTgt.id, "out", dSet.id, "subj", true);
        connect(dSet.id, "out", bDTgt.id, "cond", true);
        connect(dLp.id, "lp", dHp.id, "target", true);
        connect(dHp.id, "out", dSub.id, "a", true);
        connect(drV.id, "out", dSub.id, "b", true);
        connect(dSub.id, "out", dSetH.id, "val", true);
        connect(dLp.id, "lp", dApply.id, "target", true);
        connect(dSetH.id, "out", dApply.id, "val", true);
        connect(dSetH.id, "out", dDieCmp.id, "a", true);
        connect(dDieCmp.id, "out", bDie.id, "cond", true);
        connect(dLp.id, "lp", dKill.id, "target", true);
        seq(bDTgt, "true", [dSetH, dApply, bDie]);
        connect(bDie.id, "true", dKill.id, "exec", true);

        const y4 = 1120;
        const rs = addNode("event_game", 40, y4, { phase: "on", event: "round start" });
        const khV = getV(260, y4 + 130, "{keephealth}");
        const khCmp = cmp(460, y4 + 130, "=", "1");
        const bKh = br(660, y4);
        const rsLp = addNode("flow_loop_players", 900, y4, { scope: "players" });
        const finV = getPV(1140, y4 + 120, "finishhealth");
        const finGt = cmp(1340, y4 + 120, ">", "100");
        const bFin = br(1540, y4);
        const rsSet = addNode("act_set_prop", 1780, y4, { prop: "health" });
        connect(rs.id, "exec", bKh.id, "exec", true);
        connect(khV.id, "out", khCmp.id, "a", true);
        connect(khCmp.id, "out", bKh.id, "cond", true);
        connect(bKh.id, "true", rsLp.id, "exec", true);
        connect(rsLp.id, "body", bFin.id, "exec", true);
        connect(rsLp.id, "lp", finV.id, "player", true);
        connect(finV.id, "out", finGt.id, "a", true);
        connect(finGt.id, "out", bFin.id, "cond", true);
        connect(rsLp.id, "lp", rsSet.id, "target", true);
        connect(finV.id, "out", rsSet.id, "val", true);
        connect(bFin.id, "true", rsSet.id, "exec", true);

        const y5 = 1360;
        const re = addNode("event_game", 40, y5, { phase: "on", event: "round end" });
        const reDel = addNode("flow_delay", 260, y5, {}, { sec: "1" });
        const reLp = addNode("flow_loop_players", 500, y5, { scope: "alive players" });
        const reHp = prop(740, y5 + 110, "health");
        const reSave = setPV(960, y5, "finishhealth");
        connect(re.id, "exec", reDel.id, "exec", true);
        connect(reDel.id, "body", reLp.id, "exec", true);
        connect(reLp.id, "body", reSave.id, "exec", true);
        connect(reLp.id, "lp", reHp.id, "target", true);
        connect(reLp.id, "lp", reSave.id, "player", true);
        connect(reHp.id, "out", reSave.id, "val", true);

        const y6 = 1600;
        const cLs = addNode("event_command", 40, y6, { name: "ls" });
        const gLs = adminGate(cLs, 260, y6);
        const lsLp = addNode("flow_loop_players", 720, y6, { scope: "players" });
        const lsStar = cmp(960, y6 + 130, "=", '"*"');
        const lsName = prop(960, y6 + 220, "name");
        const lsHas = cmp(1160, y6 + 220, "contains");
        const lsMatch = addNode("pure_logic", 1360, y6 + 160, { op: "or" });
        const bLsMatch = br(1560, y6);
        const lsCur = getPV(1560, y6 + 140, "targeted");
        const lsIsSet = pred(1760, y6 + 140, "is set");
        const bLsTog = br(1960, y6);
        const lsDel = delPV(2200, y6 - 40, "targeted");
        const lsOff = chat(2440, y6 - 40, '" %red%[LifeSteal]%white% %loop-player\'s name% %red%disabled."');
        const lsOn = setPV(2200, y6 + 90, "targeted", "true");
        const lsOnMsg = chat(2440, y6 + 90, '" %red%[LifeSteal]%white% %loop-player\'s name% %green%enabled."');
        connect(gLs.id, "true", lsLp.id, "exec", true);
        connect(lsLp.id, "body", bLsMatch.id, "exec", true);
        connect(cLs.id, "argstr", lsStar.id, "a", true);
        connect(lsLp.id, "lp", lsName.id, "target", true);
        connect(lsName.id, "out", lsHas.id, "a", true);
        connect(cLs.id, "argstr", lsHas.id, "b", true);
        connect(lsStar.id, "out", lsMatch.id, "a", true);
        connect(lsHas.id, "out", lsMatch.id, "b", true);
        connect(lsMatch.id, "out", bLsMatch.id, "cond", true);
        connect(bLsMatch.id, "true", bLsTog.id, "exec", true);
        connect(lsLp.id, "lp", lsCur.id, "player", true);
        connect(lsCur.id, "out", lsIsSet.id, "subj", true);
        connect(lsIsSet.id, "out", bLsTog.id, "cond", true);
        connect(lsLp.id, "lp", lsDel.id, "player", true);
        connect(lsLp.id, "lp", lsOn.id, "player", true);
        seq(bLsTog, "true", [lsDel, lsOff]);
        seq(bLsTog, "false", [lsOn, lsOnMsg]);

        const y7 = 1940;
        const cMh = addNode("event_command", 40, y7, { name: "mh" });
        const gMh = adminGate(cMh, 260, y7);
        const mhNum = pred(720, y7 + 120, "is a number");
        const bMh = br(920, y7);
        const mhToN = addNode("pure_num", 1140, y7 + 120);
        const mhSet = setV(1360, y7, "{maxhealth}");
        const mhMsg = chat(1600, y7, '" %red%[LifeSteal]%white% Max health: %green%%{maxhealth}%"');
        connect(gMh.id, "true", bMh.id, "exec", true);
        connect(cMh.id, "argstr", mhNum.id, "subj", true);
        connect(mhNum.id, "out", bMh.id, "cond", true);
        connect(cMh.id, "argstr", mhToN.id, "v", true);
        connect(mhToN.id, "out", mhSet.id, "val", true);
        seq(bMh, "true", [mhSet, mhMsg]);

        const y8 = 2180;
        const cHp = addNode("event_command", 40, y8, { name: "hp" });
        const gHp = adminGate(cHp, 260, y8);
        const hpNum = pred(720, y8 + 120, "is a number");
        const bHp = br(920, y8);
        const hpToN = addNode("pure_num", 1140, y8 + 120);
        const hpSet = setV(1360, y8, "{healthdrain}");
        const hpMsg = chat(1600, y8, '" %red%[LifeSteal]%white% Health drain/s: %green%%{healthdrain}%"');
        connect(gHp.id, "true", bHp.id, "exec", true);
        connect(cHp.id, "argstr", hpNum.id, "subj", true);
        connect(hpNum.id, "out", bHp.id, "cond", true);
        connect(cHp.id, "argstr", hpToN.id, "v", true);
        connect(hpToN.id, "out", hpSet.id, "val", true);
        seq(bHp, "true", [hpSet, hpMsg]);

        const y9 = 2420;
        const cKh = addNode("event_command", 40, y9, { name: "kh" });
        const gKh = adminGate(cKh, 260, y9);
        const khOnCmp = cmp(720, y9 + 120, "=", '"on"');
        const bKhCmd = br(920, y9);
        connect(gKh.id, "true", bKhCmd.id, "exec", true);
        connect(cKh.id, "argstr", khOnCmp.id, "a", true);
        connect(khOnCmp.id, "out", bKhCmd.id, "cond", true);
        seq(bKhCmd, "true", [setV(1160, y9 - 30, "{keephealth}", "1"), chat(1400, y9 - 30, '" %red%[LifeSteal]%white% Keep health %green%enabled."')]);
        seq(bKhCmd, "false", [setV(1160, y9 + 80, "{keephealth}", "0"), chat(1400, y9 + 80, '" %red%[LifeSteal]%white% Keep health %red%disabled."')]);

        const y10 = 2660;
        const cLm = addNode("event_command", 40, y10, { name: "lm" });
        const gLm = adminGate(cLm, 260, y10);
        const lmNum = pred(720, y10 + 120, "is a number");
        const bLm = br(920, y10);
        const lmToN = addNode("pure_num", 1140, y10 + 120);
        const lmSet = setV(1360, y10, "{multiplier}");
        const lmMsg = chat(1600, y10, '" %red%[LifeSteal]%white% Multiplier: %green%%{multiplier}%"');
        connect(gLm.id, "true", bLm.id, "exec", true);
        connect(cLm.id, "argstr", lmNum.id, "subj", true);
        connect(lmNum.id, "out", bLm.id, "cond", true);
        connect(cLm.id, "argstr", lmToN.id, "v", true);
        connect(lmToN.id, "out", lmSet.id, "val", true);
        seq(bLm, "true", [lmSet, lmMsg]);

        const y11 = 2900;
        const cHud = addNode("event_command", 40, y11, { name: "hud" });
        const gHud = adminGate(cHud, 260, y11);
        const hudSub = addNode("pure_math", 720, y11 + 120, { op: "-" }, { a: "1" });
        const hudCur = getV(520, y11 + 130, "{hud_attacker}");
        const hudSetA = setV(940, y11, "{hud_attacker}");
        const hudSetV = setV(1180, y11, "{hud_victim}");
        const hudMsg = chat(1420, y11, '" %red%[LifeSteal]%white% HUD toggled: %green%%{hud_attacker}%"');
        connect(hudCur.id, "out", hudSub.id, "b", true);
        connect(hudSub.id, "out", hudSetA.id, "val", true);
        connect(hudSetA.id, "out", hudSetV.id, "val", true);
        seq(gHud, "true", [hudSetA, hudSetV, hudMsg]);

        const y12 = 3120;
        const cHelp = addNode("event_command", 40, y12, { name: "lshelp" });
        const gHelp = adminGate(cHelp, 260, y12);
        connect(gHelp.id, "true", chat(720, y12, '" %red%[LifeSteal]%white% Commands: !ls <*|name> | !mh <num> | !hp <num> | !kh <on|off> | !lm <num> | !hud"').id, "exec", true);
    },

    knife(api) {
        const { addNode, connect } = api;
        const seq = (start, pin, list) => {
            let p = start, pp = pin;
            for (const n of list) {
                connect(p.id, pp, n.id, "exec", true);
                p = n; pp = "exec";
            }
            return p;
        };
        const setV = (x, y, v, val) => addNode("act_set_var", x, y, { var: v }, val !== undefined ? { val } : {});
        const setPV = (x, y, name, val) => addNode("act_set_pvar", x, y, { name }, val !== undefined ? { val } : {});
        const getPV = (x, y, name) => addNode("pure_pvar", x, y, { name });
        const delPV = (x, y, name) => addNode("act_del_pvar", x, y, { name });
        const cmp = (x, y, op, b) => addNode("pure_compare", x, y, { op }, b !== undefined ? { b } : {});
        const prop = (x, y, p) => addNode("pure_prop", x, y, { prop: p });
        const br = (x, y) => addNode("flow_branch", x, y);

        const y0 = 40;
        const disc = addNode("event_listener", 40, y0, { listener: "on client disconnect" });
        const d1 = delPV(280, y0, "hold_start");
        const d2 = delPV(520, y0, "thrown_knife");
        connect(disc.id, "player", d1.id, "player", true);
        connect(disc.id, "player", d2.id, "player", true);
        seq(disc, "exec", [d1, d2]);

        const y1 = 240;
        const tick = addNode("event_listener", 40, y1, { listener: "every tick" });
        const lp = addNode("flow_loop_players", 280, y1, { scope: "alive players" });
        connect(tick.id, "exec", lp.id, "exec", true);

        const wep = prop(520, y1 + 130, "active weapon");
        const wName = prop(720, y1 + 130, "designer name");
        const isKnife = cmp(920, y1 + 130, "contains", '"knife"');
        const holdBtn = addNode("pure_holding", 920, y1 + 230, { btn: "attack2" });
        const canCharge = addNode("pure_logic", 1120, y1 + 160, { op: "and" });
        const bCharge = br(1320, y1);
        connect(lp.id, "body", bCharge.id, "exec", true);
        connect(lp.id, "lp", wep.id, "target", true);
        connect(wep.id, "out", wName.id, "target", true);
        connect(wName.id, "out", isKnife.id, "a", true);
        connect(lp.id, "lp", holdBtn.id, "target", true);
        connect(isKnife.id, "out", canCharge.id, "a", true);
        connect(holdBtn.id, "out", canCharge.id, "b", true);
        connect(canCharge.id, "out", bCharge.id, "cond", true);

        const clrHold = delPV(1560, y1 + 140, "hold_start");
        connect(lp.id, "lp", clrHold.id, "player", true);
        connect(bCharge.id, "false", clrHold.id, "exec", true);

        const hsGet = getPV(1560, y1 - 140, "hold_start");
        const hsNotSet = addNode("pure_pred", 1760, y1 - 140, { pred: "is not set" });
        const bInit = br(1960, y1 - 20);
        const srvT = addNode("pure_server", 1960, y1 - 140, { info: "server time" });
        const hsSet = setPV(2200, y1 - 60, "hold_start");
        connect(bCharge.id, "true", bInit.id, "exec", true);
        connect(lp.id, "lp", hsGet.id, "player", true);
        connect(hsGet.id, "out", hsNotSet.id, "subj", true);
        connect(hsNotSet.id, "out", bInit.id, "cond", true);
        connect(lp.id, "lp", hsSet.id, "player", true);
        connect(srvT.id, "out", hsSet.id, "val", true);
        connect(bInit.id, "true", hsSet.id, "exec", true);

        const heldSub = addNode("pure_math", 2200, y1 + 90, { op: "-" });
        const progDiv = addNode("pure_math", 2400, y1 + 90, { op: "/" }, { b: "0.8" });
        const progClamp = addNode("pure_clamp", 2600, y1 + 90, {}, { min: "0", max: "1" });
        const setProg = setV(2820, y1 - 20, "{_progress}");
        connect(srvT.id, "out", heldSub.id, "a", true);
        connect(hsGet.id, "out", heldSub.id, "b", true);
        connect(heldSub.id, "out", progDiv.id, "a", true);
        connect(progDiv.id, "out", progClamp.id, "v", true);
        connect(progClamp.id, "out", setProg.id, "val", true);

        const mul20 = addNode("pure_math", 2820, y1 + 120, { op: "*" }, { b: "20" });
        const flrF = addNode("pure_round", 3020, y1 + 120, { fn: "floor" });
        const repF = addNode("pure_repeat", 3220, y1 + 100, {}, { str: '"█"' });
        const subE = addNode("pure_math", 3020, y1 + 220, { op: "-" }, { a: "20" });
        const repE = addNode("pure_repeat", 3220, y1 + 220, {}, { str: '"▒"' });
        const barCat = addNode("pure_math", 3440, y1 + 150, { op: "+" });
        const sendBar = addNode("act_send", 3660, y1 - 20, { mode: "center html" });
        connect(setProg.id, "out", mul20.id, "a", true);
        connect(mul20.id, "out", flrF.id, "v", true);
        connect(flrF.id, "out", repF.id, "n", true);
        connect(flrF.id, "out", subE.id, "b", true);
        connect(subE.id, "out", repE.id, "n", true);
        connect(repF.id, "out", barCat.id, "a", true);
        connect(repE.id, "out", barCat.id, "b", true);
        connect(barCat.id, "out", sendBar.id, "msg", true);
        connect(lp.id, "lp", sendBar.id, "target", true);

        const readyCmp = cmp(3660, y1 + 120, ">=", "1");
        const bThrow = br(3880, y1 - 20);
        connect(setProg.id, "out", readyCmp.id, "a", true);
        connect(readyCmp.id, "out", bThrow.id, "cond", true);
        seq(bInit, "next", [setProg, sendBar, bThrow]);

        const fwd = addNode("pure_forward", 4120, y1 + 110);
        const eyeP = prop(4120, y1 + 200, "eye position");
        const eyeA = prop(4120, y1 + 290, "eye angles");
        const offMul = addNode("pure_math", 4320, y1 + 110, { op: "*" }, { b: "45" });
        const spawnP = addNode("pure_math", 4520, y1 + 140, { op: "+" });
        const velMul = addNode("pure_math", 4320, y1 + 210, { op: "*" }, { b: "2200" });
        const saveW = setV(4120, y1 - 40, "{_knife}");
        const dropW = addNode("act_strip", 4360, y1 - 40, { act: "drop active weapon of" });
        const nf = addNode("flow_next_frame", 4600, y1 - 40);
        const flyProp = addNode("act_set_prop", 4840, y1 - 80, { prop: "move type" }, { target: "{_knife}", val: "movetype_fly" });
        const tpKnife = addNode("act_teleport", 5100, y1 - 80, {}, { target: "{_knife}" });
        const delAfter = addNode("flow_delay", 5360, y1 - 80, {}, { sec: "2" });
        const rmKnife = addNode("act_remove_ent", 5600, y1 - 80, {}, { ent: "{_knife}" });
        const giveBack = addNode("act_give", 5840, y1 - 80, {}, { item: '"weapon_knife"' });
        const resetH = delPV(4840, y1 + 90, "hold_start");

        connect(lp.id, "lp", fwd.id, "target", true);
        connect(lp.id, "lp", eyeP.id, "target", true);
        connect(lp.id, "lp", eyeA.id, "target", true);
        connect(fwd.id, "out", offMul.id, "a", true);
        connect(eyeP.id, "out", spawnP.id, "a", true);
        connect(offMul.id, "out", spawnP.id, "b", true);
        connect(fwd.id, "out", velMul.id, "a", true);
        connect(wep.id, "out", saveW.id, "val", true);
        connect(lp.id, "lp", dropW.id, "target", true);
        connect(spawnP.id, "out", tpKnife.id, "pos", true);
        connect(eyeA.id, "out", tpKnife.id, "ang", true);
        connect(velMul.id, "out", tpKnife.id, "vel", true);
        connect(lp.id, "lp", giveBack.id, "target", true);
        connect(lp.id, "lp", resetH.id, "player", true);

        seq(bThrow, "true", [saveW, dropW, nf]);
        seq(nf, "body", [flyProp, tpKnife, delAfter]);
        seq(delAfter, "body", [rmKnife, giveBack]);
        connect(nf.id, "next", resetH.id, "exec", true);
    },

    teleport(api) {
        const { addNode, connect } = api;
        const ev = addNode("event_game", 36, 60, { phase: "on", event: "bullet impact" });
        const add5 = addNode("pure_math", 276, 168, { op: "+" }, { b: "5" });
        const vec = addNode("pure_vec", 492, 144);
        const tp = addNode("act_teleport", 708, 60);
        const msg = addNode("act_send", 960, 60, { mode: "center" }, { msg: '"Teleported!"' });
        connect(ev.id, "exec", tp.id, "exec", true);
        connect(tp.id, "exec", msg.id, "exec", true);
        connect(ev.id, "player", tp.id, "target", true);
        connect(ev.id, "player", msg.id, "target", true);
        connect(ev.id, "x", vec.id, "x", true);
        connect(ev.id, "y", add5.id, "a", true);
        connect(add5.id, "out", vec.id, "y", true);
        connect(ev.id, "z", vec.id, "z", true);
        connect(vec.id, "out", tp.id, "pos", true);
    },

    glow(api) {
        const { addNode, connect } = api;
        const cmd = addNode("event_command", 36, 60, { name: "wh" });
        const lp = addNode("flow_loop_players", 264, 60, { scope: "alive players" });
        const gl = addNode("act_glow", 516, 60, { color: "red", scope: "enemies" });
        connect(cmd.id, "exec", lp.id, "exec", true);
        connect(lp.id, "body", gl.id, "exec", true);
        connect(lp.id, "lp", gl.id, "target", true);
    },

    prop(api) {
        const { addNode, connect } = api;
        const cmd = addNode("event_command", 36, 60, { name: "fence" });
        const sp = addNode("act_spawn", 264, 60, { kind: "prop" });
        const col = addNode("act_color", 612, 60, {}, { r: "255", g: "80", b: "80", a: "255" });
        connect(cmd.id, "exec", sp.id, "exec", true);
        connect(sp.id, "exec", col.id, "exec", true);
        connect(sp.id, "ent", col.id, "target", true);
    },

    empty() {}
};
