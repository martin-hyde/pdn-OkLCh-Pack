using System.IO.Compression;

namespace PerceptualColor;

internal static class PackedShaderBytecode
{
    // The CLR decompresses once per plugin. Slider updates and device recreation
    // reuse the exact same bytecode, including the compiler's shader-linking data.
    internal static readonly ReadOnlyMemory<byte> Value = Load();

    private static byte[] Load()
    {
        using var resource = typeof(PackedShaderBytecode).Assembly.GetManifestResourceStream("OkLCh.PackedShader.br")
            ?? throw new InvalidDataException("The packed plugin shader is missing.");
        using var brotli = new BrotliStream(resource, CompressionMode.Decompress);
        using var bytecode = new MemoryStream();
        brotli.CopyTo(bytecode);
        return bytecode.ToArray();
    }
}
