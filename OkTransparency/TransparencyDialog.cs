using PerceptualColor.Controls;

namespace OkTransparency;

internal sealed class TransparencyDialog() : ColorMatchDialog<TransparencyEffect, TransparencyToken>("okTransparency", canReplace: false)
{
    protected override int GetPrimaryRgb() => Effect.PrimaryRgb;

    protected override MatchDialogState ReadSettings(TransparencyToken token) => new()
    {
        TargetRgb = token.Settings.TargetRgb,
        Match = token.Settings.Match,
        PreviewMask = token.Settings.PreviewMask,
        Decontaminate = token.Settings.Decontaminate
    };

    protected override void WriteSettings(TransparencyToken token, MatchDialogState state) => token.Settings = new()
    {
        TargetRgb = state.TargetRgb,
        Match = state.Match,
        PreviewMask = state.PreviewMask,
        Decontaminate = state.Decontaminate
    };
}
