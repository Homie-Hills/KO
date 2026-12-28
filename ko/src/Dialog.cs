using System;
using Vintagestory.API.Client;

namespace GawdAwful.KO;

public sealed partial class Knockout
{
    sealed class KnockoutDialog : GuiDialog
    {
        readonly Action<long> giveUp;
        long until;
        int lastSeconds = -1;

        public KnockoutDialog(ICoreClientAPI api, Action<long> giveUp) : base(api) => this.giveUp = giveUp;
        public override string ToggleKeyCombinationCode => null;
        public override bool DisableMouseGrab => true;
        public override bool CaptureAllInputs() => IsOpened();

        public void Update()
        {
            var player = capi.World.Player?.Entity;
            if (!IsDown(player))
            {
                if (IsOpened()) TryClose();
                until = 0;
                lastSeconds = -1;
                return;
            }
            if (until != Until(player) || !IsOpened())
            {
                until = Until(player);
                lastSeconds = -1;
                ClearComposers();
                var bounds = ElementStdBounds.AutosizedMainDialog.WithFixedAlignmentOffset(0, 40);
                var composer = capi.Gui.CreateCompo(Id + "-down", bounds)
                    .AddShadedDialogBG(ElementStdBounds.DialogBackground().WithFixedPadding(20, 14), withTitleBar: false)
                    .BeginChildElements()
                    .AddStaticText(Message("unconscious"), CairoFont.WhiteMediumText(), EnumTextOrientation.Center,
                        ElementBounds.Fixed(0, 0, 280, 28))
                    .AddDynamicText("", CairoFont.WhiteSmallText().WithOrientation(EnumTextOrientation.Center),
                        ElementBounds.Fixed(0, 34, 280, 25), "countdown");
                if (player.WatchedAttributes.GetBool(GiveUpKey))
                    composer.AddButton(Message("giveup"), GiveUp, ElementBounds.Fixed(32, 69, 216, 36),
                        EnumButtonStyle.Normal, "giveup");
                SingleComposer = composer.EndChildElements().Compose();
                TryOpen();
            }
            int seconds = player.WatchedAttributes.GetInt(SecondsKey);
            if (lastSeconds != seconds)
            {
                SingleComposer.GetDynamicText("countdown").SetNewText(Message("countdown", seconds));
                lastSeconds = seconds;
            }
        }

        bool GiveUp()
        {
            giveUp(until);
            SingleComposer.GetButton("giveup").Enabled = false;
            return true;
        }
    }
}
