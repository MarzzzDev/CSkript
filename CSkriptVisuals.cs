using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using System.Drawing;

namespace CSkript;

public partial class CSkript
{
    private enum VisScope { Specific, All, Enemies, Teammates }

    private sealed class HideRule
    {
        public VisScope Scope = VisScope.Specific;
        public int OwnerTeam;
        public readonly HashSet<int> HiddenFrom = new();
        public readonly HashSet<int> ShownTo = new();
    }

    private sealed class GlowEntry
    {
        public int TargetSlot;
        public CDynamicProp? Relay;
        public CDynamicProp? Glow;
        public Color Color;
        public int Range = 5000;
        public VisScope ViewerScope = VisScope.Specific;
        public readonly HashSet<int> Viewers = new();
        public readonly HashSet<int> BlockedViewers = new();
    }

    private readonly Dictionary<int, HideRule> hiddenPlayers = new();
    private readonly Dictionary<uint, HideRule> hiddenEntities = new();
    private readonly Dictionary<int, GlowEntry> glowEntries = new();
    private readonly HashSet<int> globalGlowViewers = new();

    private void onCheckTransmit(CCheckTransmitInfoList infoList)
    {
        if (hiddenPlayers.Count == 0 && hiddenEntities.Count == 0 && glowEntries.Count == 0)
            return;

        foreach ((CCheckTransmitInfo info, CCSPlayerController? viewer) in infoList)
        {
            if (viewer == null || !viewer.IsValid || viewer.IsBot || viewer.IsHLTV)
                continue;

            int viewerSlot = viewer.Slot;
            int viewerTeam = viewer.TeamNum;

            if (hiddenPlayers.Count > 0)
            {
                foreach (var kv in hiddenPlayers)
                {
                    int targetSlot = kv.Key;
                    if (targetSlot == viewerSlot)
                        continue;

                    var target = Utilities.GetPlayerFromSlot(targetSlot);
                    if (target == null || !target.IsValid || !target.PawnIsAlive)
                        continue;

                    if (!shouldHide(kv.Value, target.TeamNum, viewerSlot, viewerTeam))
                        continue;

                    var pawn = target.PlayerPawn?.Value;
                    if (pawn == null || !pawn.IsValid)
                        continue;

                    info.TransmitEntities.Remove(pawn);
                    var weapons = pawn.WeaponServices?.MyWeapons;
                    if (weapons != null)
                    {
                        foreach (var h in weapons)
                        {
                            var w = h.Value;
                            if (w != null && w.IsValid)
                                info.TransmitEntities.Remove(w);
                        }
                    }
                }
            }

            if (hiddenEntities.Count > 0)
            {
                foreach (var kv in hiddenEntities)
                {
                    if (!shouldHide(kv.Value, kv.Value.OwnerTeam, viewerSlot, viewerTeam))
                        continue;
                    info.TransmitEntities.Remove((int)kv.Key);
                }
            }

            if (glowEntries.Count > 0)
            {
                bool isGlobalViewer = globalGlowViewers.Contains(viewerSlot);
                foreach (var kv in glowEntries)
                {
                    var entry = kv.Value;
                    var relay = entry.Relay;
                    var glow = entry.Glow;
                    if (relay == null || !relay.IsValid || glow == null || !glow.IsValid)
                        continue;

                    bool canSee = false;
                    if (viewerSlot != entry.TargetSlot && !entry.BlockedViewers.Contains(viewerSlot))
                    {
                        var target = Utilities.GetPlayerFromSlot(entry.TargetSlot);
                        int targetTeam = target != null && target.IsValid ? target.TeamNum : 0;
                        if (entry.Viewers.Contains(viewerSlot))
                            canSee = true;
                        else if (entry.ViewerScope == VisScope.All)
                            canSee = true;
                        else if (entry.ViewerScope == VisScope.Enemies)
                            canSee = targetTeam != viewerTeam && targetTeam >= 2 && viewerTeam >= 2;
                        else if (entry.ViewerScope == VisScope.Teammates)
                            canSee = targetTeam == viewerTeam && targetTeam >= 2;
                        else if (isGlobalViewer)
                            canSee = true;
                    }

                    if (!canSee)
                    {
                        info.TransmitEntities.Remove(relay);
                        info.TransmitEntities.Remove(glow);
                    }
                }
            }
        }
    }

    private static bool shouldHide(HideRule rule, int targetTeam, int viewerSlot, int viewerTeam)
    {
        if (rule.ShownTo.Contains(viewerSlot))
            return false;
        if (rule.HiddenFrom.Contains(viewerSlot))
            return true;
        return rule.Scope switch
        {
            VisScope.All => true,
            VisScope.Enemies => targetTeam >= 2 && viewerTeam >= 2 && targetTeam != viewerTeam,
            VisScope.Teammates => targetTeam >= 2 && targetTeam == viewerTeam,
            _ => false
        };
    }

    private void hideTargetFrom(object? target, string scopeText, CCSPlayerController? viewer)
    {
        var pc = toController(target);
        HideRule rule;
        if (pc != null && pc.IsValid)
        {
            if (!hiddenPlayers.TryGetValue(pc.Slot, out rule!))
            {
                rule = new HideRule { OwnerTeam = pc.TeamNum };
                hiddenPlayers[pc.Slot] = rule;
            }
            rule.OwnerTeam = pc.TeamNum;
        }
        else
        {
            var ent = toEntity(target);
            if (ent == null || !ent.IsValid)
                return;
            if (!hiddenEntities.TryGetValue(ent.Index, out rule!))
            {
                rule = new HideRule { OwnerTeam = ent.TeamNum };
                hiddenEntities[ent.Index] = rule;
            }
            rule.OwnerTeam = ent.TeamNum;
        }

        if (viewer != null && viewer.IsValid)
        {
            rule.ShownTo.Remove(viewer.Slot);
            rule.HiddenFrom.Add(viewer.Slot);
            return;
        }

        string low = scopeText.Trim().ToLower();
        rule.ShownTo.Clear();
        if (low is "all" or "everyone") rule.Scope = VisScope.All;
        else if (low is "enemies" or "enemy") rule.Scope = VisScope.Enemies;
        else if (low is "teammates" or "team" or "allies") rule.Scope = VisScope.Teammates;
    }

    private void showTargetTo(object? target, string scopeText, CCSPlayerController? viewer)
    {
        var pc = toController(target);
        HideRule? rule = null;
        if (pc != null && pc.IsValid)
            hiddenPlayers.TryGetValue(pc.Slot, out rule);
        else
        {
            var ent = toEntity(target);
            if (ent != null && ent.IsValid)
                hiddenEntities.TryGetValue(ent.Index, out rule);
        }

        if (rule == null)
            return;

        if (viewer != null && viewer.IsValid)
        {
            rule.HiddenFrom.Remove(viewer.Slot);
            if (rule.Scope != VisScope.Specific)
                rule.ShownTo.Add(viewer.Slot);
            return;
        }

        string low = scopeText.Trim().ToLower();
        if (low is "all" or "everyone" or "")
        {
            if (pc != null && pc.IsValid) hiddenPlayers.Remove(pc.Slot);
            else if (toEntity(target) is CBaseEntity e && e.IsValid) hiddenEntities.Remove(e.Index);
        }
        else if (low is "enemies" or "enemy" && rule.Scope == VisScope.Enemies)
        {
            rule.Scope = VisScope.Specific;
        }
        else if (low is "teammates" or "team" or "allies" && rule.Scope == VisScope.Teammates)
        {
            rule.Scope = VisScope.Specific;
        }
    }

    private void clearVisibilityOf(object? target)
    {
        var pc = toController(target);
        if (pc != null && pc.IsValid)
        {
            hiddenPlayers.Remove(pc.Slot);
            return;
        }
        var ent = toEntity(target);
        if (ent != null && ent.IsValid)
            hiddenEntities.Remove(ent.Index);
    }

    private void clearAllVisibility()
    {
        hiddenPlayers.Clear();
        hiddenEntities.Clear();
    }

    private void setEntityGlow(CCSPlayerController target, int r, int g, int b, int range, string? scopeText, CCSPlayerController? viewer)
    {
        if (!target.IsValid || !target.PawnIsAlive)
            return;

        var pawn = target.PlayerPawn?.Value;
        if (pawn == null || !pawn.IsValid)
            return;

        var col = Color.FromArgb(255, Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));

        if (glowEntries.TryGetValue(target.Slot, out var existing)
            && existing.Relay != null && existing.Relay.IsValid
            && existing.Glow != null && existing.Glow.IsValid)
        {
            if (existing.Color != col || existing.Range != range)
            {
                existing.Color = col;
                existing.Range = range;
                existing.Glow.Glow.GlowColorOverride = col;
                existing.Glow.Glow.GlowRange = range;
            }
            applyGlowViewer(existing, scopeText, viewer, true);
            return;
        }

        removeEntityGlow(target);

        string modelName = pawn.CBodyComponent?.SceneNode?.GetSkeletonInstance()?.ModelState?.ModelName ?? "";
        if (string.IsNullOrEmpty(modelName))
            return;

        var relay = Utilities.CreateEntityByName<CDynamicProp>("prop_dynamic");
        var glow = Utilities.CreateEntityByName<CDynamicProp>("prop_dynamic");
        if (relay == null || glow == null)
        {
            if (relay != null && relay.IsValid) relay.Remove();
            if (glow != null && glow.IsValid) glow.Remove();
            return;
        }

        relay.Spawnflags = 256u;
        relay.RenderMode = RenderMode_t.kRenderNone;
        relay.DispatchSpawn();
        relay.SetModel(modelName);
        relay.Effects = 1 | 16 | 64;
        relay.AcceptInput("FollowEntity", pawn, relay, "!activator");

        glow.Spawnflags = 256u;
        glow.Render = Color.FromArgb(1, 255, 255, 255);
        glow.DispatchSpawn();
        glow.SetModel(modelName);
        glow.Effects = 1 | 16 | 64;
        glow.AcceptInput("FollowEntity", relay, glow, "!activator");

        glow.Glow.GlowColorOverride = col;
        glow.Glow.GlowRange = range;
        glow.Glow.GlowTeam = -1;
        glow.Glow.GlowType = 3;
        glow.Glow.GlowRangeMin = 100;

        var entry = new GlowEntry
        {
            TargetSlot = target.Slot,
            Relay = relay,
            Glow = glow,
            Color = col,
            Range = range
        };
        applyGlowViewer(entry, scopeText, viewer, true);
        glowEntries[target.Slot] = entry;
    }

    private static void applyGlowViewer(GlowEntry entry, string? scopeText, CCSPlayerController? viewer, bool show)
    {
        if (viewer != null && viewer.IsValid)
        {
            if (show)
            {
                entry.BlockedViewers.Remove(viewer.Slot);
                entry.Viewers.Add(viewer.Slot);
            }
            else
            {
                entry.Viewers.Remove(viewer.Slot);
                entry.BlockedViewers.Add(viewer.Slot);
            }
            return;
        }

        if (string.IsNullOrWhiteSpace(scopeText))
            return;

        string low = scopeText.Trim().ToLower();
        if (show)
        {
            entry.BlockedViewers.Clear();
            if (low is "all" or "everyone") entry.ViewerScope = VisScope.All;
            else if (low is "enemies" or "enemy") entry.ViewerScope = VisScope.Enemies;
            else if (low is "teammates" or "team" or "allies") entry.ViewerScope = VisScope.Teammates;
        }
        else
        {
            if (low is "all" or "everyone")
            {
                entry.ViewerScope = VisScope.Specific;
                entry.Viewers.Clear();
            }
            else if (low is "enemies" or "enemy" && entry.ViewerScope == VisScope.Enemies)
                entry.ViewerScope = VisScope.Specific;
            else if (low is "teammates" or "team" or "allies" && entry.ViewerScope == VisScope.Teammates)
                entry.ViewerScope = VisScope.Specific;
        }
    }

    private void removeEntityGlow(CCSPlayerController target)
    {
        if (!target.IsValid)
            return;
        removeEntityGlowBySlot(target.Slot);
    }

    private void removeEntityGlowBySlot(int slot)
    {
        if (!glowEntries.TryGetValue(slot, out var entry))
            return;
        if (entry.Glow != null && entry.Glow.IsValid)
            entry.Glow.Remove();
        if (entry.Relay != null && entry.Relay.IsValid)
            entry.Relay.Remove();
        glowEntries.Remove(slot);
    }

    private void clearAllGlows()
    {
        foreach (var entry in glowEntries.Values)
        {
            if (entry.Glow != null && entry.Glow.IsValid)
                entry.Glow.Remove();
            if (entry.Relay != null && entry.Relay.IsValid)
                entry.Relay.Remove();
        }
        glowEntries.Clear();
        globalGlowViewers.Clear();
    }

    private void setGlobalGlowViewer(CCSPlayerController viewer, bool enabled)
    {
        if (!viewer.IsValid)
            return;
        if (enabled) globalGlowViewers.Add(viewer.Slot);
        else globalGlowViewers.Remove(viewer.Slot);
    }

    public bool playerIsGlowing(object? target)
    {
        var pc = toController(target);
        return pc != null && pc.IsValid && glowEntries.TryGetValue(pc.Slot, out var e)
            && e.Glow != null && e.Glow.IsValid;
    }

    public bool playerIsHidden(object? target)
    {
        var pc = toController(target);
        if (pc != null && pc.IsValid)
            return hiddenPlayers.ContainsKey(pc.Slot);
        var ent = toEntity(target);
        return ent != null && ent.IsValid && hiddenEntities.ContainsKey(ent.Index);
    }
}
