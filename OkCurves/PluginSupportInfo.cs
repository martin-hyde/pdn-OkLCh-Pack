using PaintDotNet;

namespace OkCurves;

public sealed class PluginSupportInfo : IPluginSupportInfo
{
    public string DisplayName => "okCurves";
    public string Author => "MartinHyde";
    public string Copyright => "Copyright © 2026 MartinHyde";
    public Version Version => GetType().Assembly.GetName().Version!;
    public Uri WebsiteUri { get; } = new("https://github.com/martin-hyde/pdn-OkLCh-Pack");
}
