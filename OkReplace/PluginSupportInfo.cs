using PaintDotNet;

namespace OkReplace;

public sealed class PluginSupportInfo : IPluginSupportInfo
{
    public string DisplayName => "okReplace";
    public string Author => "MartinHyde";
    public string Copyright => "Copyright © 2026 MartinHyde";
    public Version Version => GetType().Assembly.GetName().Version!;
    public Uri WebsiteUri { get; } = new("https://github.com/martin-hyde/pdn-OkLCh-Pack");
}
