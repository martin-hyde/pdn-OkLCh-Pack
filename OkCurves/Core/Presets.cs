using System.Text.Json;
using System.Text.Json.Serialization;

namespace OkCurves.Core;

public sealed record CurvePreset(int Version, string Name, CurvesSettings Settings);

public static class Presets
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };
    public static string Serialize(string name, CurvesSettings settings)
    {
        settings.Validate(); ValidateName(name);
        return JsonSerializer.Serialize(new CurvePreset(1, name.Trim(), settings), Json);
    }
    public static CurvePreset Deserialize(string json)
    {
        if (json.Length > 512 * 1024) throw new ArgumentException("Preset is too large.");
        var preset = JsonSerializer.Deserialize<CurvePreset>(json, Json) ?? throw new ArgumentException("Empty preset.");
        if (preset.Version != 1) throw new ArgumentException("Unsupported preset version.");
        ValidateName(preset.Name);
        if (preset.Settings is null) throw new ArgumentException("Missing preset settings.");
        preset.Settings.Validate();
        return preset;
    }
    public static CurvePreset Read(string file)
    {
        if (new FileInfo(file).Length > 512 * 1024) throw new ArgumentException("Preset is too large.");
        return Deserialize(File.ReadAllText(file));
    }
    public static void Save(string file, string name, CurvesSettings settings)
    {
        string json = Serialize(name, settings);
        string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temporary, json); File.Move(temporary, file, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    private static void ValidateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100) throw new ArgumentException("Preset names must contain 1–100 characters.");
    }
}
