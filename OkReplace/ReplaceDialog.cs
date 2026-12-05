using PerceptualColor.Controls;

namespace OkReplace;

internal sealed class ReplaceDialog() : ColorMatchDialog<ReplaceEffect, ReplaceToken>("okReplace", canReplace: true)
{
    protected override int GetPrimaryRgb() => Effect.PrimaryRgb;

    protected override MatchDialogState ReadSettings(ReplaceToken token) => new()
    {
        TargetRgb = token.Settings.SourceRgb,
        ReplacementRgb = token.Settings.ReplacementRgb,
        ReplacementMode = token.Settings.ReplacementMode,
        Match = token.Settings.Match,
        PreviewMask = token.Settings.PreviewMask
    };

    protected override void WriteSettings(ReplaceToken token, MatchDialogState state) => token.Settings = new()
    {
        SourceRgb = state.TargetRgb,
        ReplacementRgb = state.ReplacementRgb,
        ReplacementMode = state.ReplacementMode,
        Match = state.Match,
        PreviewMask = state.PreviewMask
    };
}
