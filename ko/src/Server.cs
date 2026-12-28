using System;
using System.Collections.Generic;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Vintagestory.Server;

namespace GawdAwful.KO;

public sealed partial class Knockout
{
    const string ConfigFile = Id + ".json";
    const string CuffsEligibilityKey = "gako-cuffs-eligibility";
    static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    readonly Dictionary<long, DamageSource> causes = new();
    readonly HashSet<long> respawning = new();
    KnockoutConfig config;
    ICoreServerAPI server;
    bool usesHoldToBind;

    public override void StartServerSide(ICoreServerAPI api)
    {
        server = api;
        usesHoldToBind = api.ModLoader.GetMod("gahandcuffs")?.Info.Version == "0.3.0";
        try
        {
            config = api.LoadModConfig<KnockoutConfig>(ConfigFile);
            if (config == null) api.StoreModConfig(config = new KnockoutConfig(), ConfigFile);
        }
        catch (Exception ex)
        {
            api.Logger.Warning("[gako] Could not load {0}. Using defaults. {1}", ConfigFile, ex.Message);
            config = new KnockoutConfig();
        }
        config.RespawnSeconds = Math.Clamp(config.RespawnSeconds, 1, 3600);

        harmony = new Harmony(Id + ".server");
        void Patch(Type type, string method, string prefix) =>
            harmony.Patch(AccessTools.Method(type, method), prefix: new HarmonyMethod(typeof(Knockout), prefix));
        Patch(typeof(EntityPlayer), nameof(EntityPlayer.Die), nameof(BeforeDeath));
        Patch(typeof(EntityPlayer), nameof(EntityPlayer.ShouldReceiveDamage), nameof(BeforeDamage));
        Patch(typeof(EntityPlayer), nameof(EntityPlayer.GetWalkSpeedMultiplier), nameof(BeforeWalkSpeed));
        Patch(AccessTools.TypeByName("Vintagestory.Server.ServerSystemInventory"), "HandleHandInteraction", nameof(BeforeHandUse));

        api.Network.GetChannel(Id).SetMessageHandler<KnockoutRequest>(HandleRequest);
        api.Event.OnPlayerInteractEntity += OnInteract;
        api.Event.CanUseBlock += (p, _) => !IsDown(p.Entity);
        api.Event.CanPlaceOrBreakBlock += (IServerPlayer p, BlockSelection _, out string claimant) =>
        {
            claimant = IsDown(p.Entity) ? "unconscious" : null;
            return claimant == null;
        };
        api.Event.PlayerNowPlaying += p => UpdatePlayer(p);
        api.Event.PlayerDeath += OnDeath;
        api.Event.PlayerDisconnect += p =>
        {
            causes.Remove(p.Entity.EntityId);
            respawning.Remove(p.Entity.EntityId);
        };
        api.Event.RegisterGameTickListener(_ =>
        {
            foreach (var player in api.World.AllOnlinePlayers)
                if (player is IServerPlayer connected) UpdatePlayer(connected);
        }, 100);
    }

    static bool BeforeDeath(EntityPlayer __instance, EnumDespawnReason __0, DamageSource __1)
    {
        if (__0 != EnumDespawnReason.Death || !__instance.Alive || __instance.Api is not ICoreServerAPI api) return true;
        var mod = api.ModLoader.GetModSystem<Knockout>();
        if (mod.respawning.Contains(__instance.EntityId)) return true;
        var health = __instance.GetBehavior<EntityBehaviorHealth>();
        if (__1 == null || health == null || health.Health > 0)
        {
            mod.Clear(__instance);
            return true;
        }
        if (!IsDown(__instance)) mod.Enter(__instance, __1);
        return false;
    }

    static bool BeforeDamage(EntityPlayer __instance, ref bool __result)
    {
        if (!IsDown(__instance)) return true;
        __result = false;
        return false;
    }

    static bool BeforeWalkSpeed(EntityPlayer __instance, ref double __result)
    {
        if (!IsDown(__instance)) return true;
        __result = 0;
        return false;
    }

    static bool BeforeHandUse(ConnectedClient __1) => !IsDown(__1.Player?.Entity);

    void Enter(EntityPlayer player, DamageSource cause)
    {
        causes[player.EntityId] = cause;
        player.GetBehavior<EntityBehaviorHealth>().Health = 1;
        player.TryStopHandAction(true, EnumItemUseCancelReason.Death);
        if (player.WatchedAttributes.GetInt(CuffsKey) < 3) player.TryUnmount();
        StopControls(player);
        player.WatchedAttributes.SetBool(GiveUpKey, config.AllowGiveUp);
        player.WatchedAttributes.SetBool(ReviveKey, config.AllowRevive);
        player.WatchedAttributes.SetInt(SecondsKey, config.RespawnSeconds);
        player.WatchedAttributes.SetLong(UntilKey, Now + config.RespawnSeconds * 1000L);
        AllowHoldToBind(player);
    }

    void UpdatePlayer(IServerPlayer connected)
    {
        var player = connected.Entity;
        if (!IsDown(player)) return;
        long remaining = Until(player) - Now;
        if (remaining <= 0)
        {
            Finish(player);
            return;
        }
        StopControls(player);
        AllowHoldToBind(player);
        int seconds = (int)Math.Ceiling(remaining / 1000d);
        if (player.WatchedAttributes.GetInt(SecondsKey) != seconds)
            player.WatchedAttributes.SetInt(SecondsKey, seconds);
        if (player.WatchedAttributes.GetBool(GiveUpKey) != config.AllowGiveUp)
            player.WatchedAttributes.SetBool(GiveUpKey, config.AllowGiveUp);
        if (player.WatchedAttributes.GetBool(ReviveKey) != config.AllowRevive)
            player.WatchedAttributes.SetBool(ReviveKey, config.AllowRevive);
    }

    void Clear(EntityPlayer player)
    {
        causes.Remove(player.EntityId);
        if (Until(player) == 0) return;
        if (player.Attributes.GetBool(CuffsEligibilityKey))
        {
            if (player.WatchedAttributes.GetInt(CuffsKey) == 1)
                player.WatchedAttributes.SetInt(CuffsKey, 0);
            player.Attributes.RemoveAttribute(CuffsEligibilityKey);
        }
        player.WatchedAttributes.SetLong(UntilKey, 0);
        player.WatchedAttributes.SetInt(SecondsKey, 0);
        player.WatchedAttributes.SetBool(GiveUpKey, false);
        player.WatchedAttributes.SetBool(ReviveKey, false);
    }

    void AllowHoldToBind(EntityPlayer player)
    {
        // Handcuffs 0.3.0 accepts its surrendered state for a first binding. It
        // owns the hold checks, consumption and the transition to a real binding.
        if (!usesHoldToBind || player.WatchedAttributes.GetInt(CuffsKey) != 0) return;
        player.Attributes.SetBool(CuffsEligibilityKey, true);
        player.WatchedAttributes.SetInt(CuffsKey, 1);
    }

    void Finish(EntityPlayer player)
    {
        causes.TryGetValue(player.EntityId, out var cause);
        Clear(player);
        respawning.Add(player.EntityId);
        player.Die(EnumDespawnReason.Death, cause ?? new DamageSource
        {
            Source = EnumDamageSource.Internal,
            Type = EnumDamageType.BluntAttack
        });
    }

    void OnDeath(IServerPlayer player, DamageSource source)
    {
        Clear(player.Entity);
        if (!respawning.Remove(player.Entity.EntityId)) return;
        // The normal death event has now counted this death and let other mods clean up.
        server.Event.RegisterCallback(_ =>
        {
            int lives = int.TryParse(server.World.Config.GetString("playerlives"), out int limit) ? limit : -1;
            if (player.ConnectionState == EnumClientState.Playing && !player.Entity.Alive &&
                (lives < 0 || player.WorldData.Deaths < lives))
                ((ServerMain)server.World).EventManager.TriggerPlayerRespawn(player);
        }, 100);
    }

    void HandleRequest(IServerPlayer sender, KnockoutRequest request)
    {
        var actor = sender.Entity;
        if (request.TargetId == 0)
        {
            if (config.AllowGiveUp && IsDown(actor) && Until(actor) == request.Until) Finish(actor);
            return;
        }
        if (server.World.GetEntityById(request.TargetId) is EntityPlayer target && Until(target) == request.Until)
            TryRevive(sender, target);
    }

    void OnInteract(Entity target, IPlayer by, ItemSlot slot, Vec3d hit, int mode, ref EnumHandling handling)
    {
        if (IsDown(by.Entity))
        {
            handling = EnumHandling.PreventSubsequent;
            return;
        }
        if (handling != EnumHandling.PassThrough || mode != (int)EnumInteractMode.Interact ||
            target is not EntityPlayer player || !IsDown(player) || Medicine(slot) == null) return;
        handling = EnumHandling.PreventSubsequent;
        TryRevive((IServerPlayer)by, player);
    }

    void TryRevive(IServerPlayer sender, EntityPlayer target)
    {
        var actor = sender.Entity;
        if (!config.AllowRevive || !IsDown(target) || Until(target) <= Now || actor == target ||
            actor?.Alive != true || IsDown(actor) || actor.WatchedAttributes.GetInt(CuffsKey) != 0 ||
            actor.WatchedAttributes.GetLong(CarryingKey) != 0 || actor.Pos.Dimension != target.Pos.Dimension) return;
        var slot = sender.InventoryManager.ActiveHotbarSlot;
        var medicine = Medicine(slot);
        var health = target.GetBehavior<EntityBehaviorHealth>();
        if (medicine == null || !medicine.CanRevive || medicine.Health <= 0 || health == null) return;

        var eye = actor.Pos.XYZ.Add(actor.LocalEyePos);
        var center = target.Pos.XYZ.Add(0, target.SelectionBox.Y2 * .6, 0);
        if (eye.DistanceTo(center) > 3.5) return;
        var end = eye.Clone().Add(center.SubCopy(eye).Normalize().Mul(4.5));
        BlockSelection block = null;
        EntitySelection hit = null;
        actor.World.RayTraceForSelection(eye, end, ref block, ref hit, null, e => e != actor);
        if (hit?.Entity != target || slot.TakeOut(1) == null) return;

        slot.MarkDirty();
        health.Health = Math.Clamp(medicine.Health, 1f, health.MaxHealth);
        Clear(target);
        if (target.Player is IServerPlayer patient) patient.SendLocalisedMessage(0, Id + ":revived");
        sender.SendLocalisedMessage(0, Id + ":revived-target", target.Player?.PlayerName ?? target.GetName());
    }
}
