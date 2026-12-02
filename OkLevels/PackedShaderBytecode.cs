using System.IO.Compression;

namespace OkLevels;

internal static class PackedShaderBytecode
{
    // The CLR runs this once. Device recreation reuses the same unpacked bytes.
    internal static readonly ReadOnlyMemory<byte> Value = Load();

    private static byte[] Load()
    {
        using var resource = typeof(PackedShaderBytecode).Assembly.GetManifestResourceStream("OkLevels.LevelsShader.br")
            ?? throw new InvalidDataException("The packed okLevels shader is missing.");
        using var brotli = new BrotliStream(resource, CompressionMode.Decompress);
        using var bytecode = new MemoryStream();
        brotli.CopyTo(bytecode);
        return bytecode.ToArray();
    }
}
