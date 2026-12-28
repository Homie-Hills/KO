using System;
using System.Text;
using HarmonyLib;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.GameContent;

namespace GawdAwful.KO;

[ProtoContract]
public sealed class KnockoutRequest
{
    [ProtoMember(1)] public long TargetId { get; set; }
    [ProtoMember(2)] public long Until { get; set; }
}

public sealed class KnockoutConfig
{
    public int RespawnSeconds { get; set; } = 60;
    public bool AllowGiveUp { get; set; } = true;
    public bool AllowRevive { get; set; } = true;
}

public sealed partial class Knockout : ModSystem
{
    const string Id = "gako";
    const string UntilKey = "gako-until";
    const string SecondsKey = "gako-seconds";
    const string GiveUpKey = "gako-giveup";
    const string ReviveKey = "gako-revive";
    const string CuffsKey = "gahandcuffs-state";
    const string CarryingKey = "gahandcuffs-carrying";

    static long Until(EntityPlayer player) => player?.WatchedAttributes.GetLong(UntilKey) ?? 0;
    static bool IsDown(EntityPlayer player) => player?.Alive == true && Until(player) > 0;
    static CollectibleBehaviorHealingItem Medicine(ItemSlot slot) =>
        slot?.Itemstack?.Collectible.GetCollectibleBehavior(typeof(CollectibleBehaviorHealingItem), true)
            as CollectibleBehaviorHealingItem;
    static string Message(string code, params object[] args) => Lang.Get(Id + ":" + code, args);

    Harmony harmony;
    KnockoutDialog dialog;

    public override void Start(ICoreAPI api)
    {
        api.RegisterEntityBehaviorClass("gakopose", typeof(DownedPose));
        api.Network.RegisterChannel(Id).RegisterMessageType<KnockoutRequest>();
    }

    public override void StartClientSide(ICoreClientAPI api)
    {
        var channel = api.Network.GetChannel(Id);
        dialog = new KnockoutDialog(api, until => channel.SendPacket(new KnockoutRequest { Until = until }));
        api.Gui.RegisterDialog(dialog);
        api.Event.RegisterGameTickListener(_ => dialog.Update(), 100);
        api.Event.MouseDown += e =>
        {
            if (e.Handled || !api.Input.MouseGrabbed || e.Button != EnumMouseButton.Right) return;
            var actor = api.World.Player?.Entity;
            var target = api.World.Player?.CurrentEntitySelection?.Entity as EntityPlayer;
            if (IsDown(actor) || !IsDown(target) || actor == target || Medicine(actor?.RightHandItemSlot) == null) return;
            e.Handled = true;
            if (target.WatchedAttributes.GetBool(ReviveKey))
                channel.SendPacket(new KnockoutRequest { TargetId = target.EntityId, Until = Until(target) });
        };
        api.Input.InWorldAction += (EnumEntityAction action, bool down, ref EnumHandling handling) =>
        {
            if (down && IsDown(api.World.Player?.Entity)) handling = EnumHandling.PreventSubsequent;
        };
    }

    public override void Dispose()
    {
        harmony?.UnpatchAll(harmony.Id);
        dialog?.Dispose();
    }

    public sealed class DownedPose : EntityBehavior
    {
        public DownedPose(Entity entity) : base(entity) { }
        public override string PropertyName() => "gakopose";

        public override void OnGameTick(float dt)
        {
            var player = (EntityPlayer)entity;
            if (player.AnimManager?.Animator == null) return;
            bool down = IsDown(player);
            bool play = down && player.WatchedAttributes.GetInt(CuffsKey) < 3;
            var anim = player.AnimManager;
            if (play)
            {
                anim.StopAnimation("hurt");
                anim.StopAnimation("headscratch");
                anim.StopAnimation("cough");
                anim.StopAnimation("gahandsup");
            }
            SetPose(anim, play);
            if (player.TpAnimManager != anim) SetPose(player.TpAnimManager, play);
            if (down) StopControls(player);
        }

        static void SetPose(IAnimationManager anim, bool play)
        {
            if (anim?.Animator == null) return;
            bool active = anim.ActiveAnimationsByAnimCode.TryGetValue("die", out var current) && current.Code == "gako-down";
            if (active != play)
            {
                if (play) anim.StartAnimation("gako-down");
                else anim.StopAnimation("gako-down");
            }
        }

        public override void GetInfoText(StringBuilder text)
        {
            if (!IsDown((EntityPlayer)entity)) return;
            text.AppendLine(Message("unconscious"));
            if (entity.WatchedAttributes.GetBool(ReviveKey)) text.AppendLine(Message("help-revive"));
        }
    }

    static void StopControls(EntityPlayer player)
    {
        // A passenger's own controls are independent of the carrier's movement.
        player.Controls.StopAllMovement();
        player.ServerControls.StopAllMovement();
    }
}
