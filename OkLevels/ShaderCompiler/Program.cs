using System.IO.Compression;
using System.Security.Cryptography;
using ComputeSharp.D2D1.Interop;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using OkLevels;

if (args.Length != 2) throw new ArgumentException("Expected output directory and generated-source directory.");
string output = Path.GetFullPath(args[0]), generated = Path.GetFullPath(args[1]);
Directory.CreateDirectory(output);

// Keep FXC's complete bytecode, including its linking data, byte for byte.
byte[] bytecode = D2D1PixelShader.LoadBytecode<LevelsShader>().ToArray();
using var compressed = new MemoryStream();
using (var brotli = new BrotliStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true)) brotli.Write(bytecode);
using (var verify = new BrotliStream(new MemoryStream(compressed.ToArray()), CompressionMode.Decompress))
using (var unpacked = new MemoryStream())
{
    verify.CopyTo(unpacked);
    if (!unpacked.ToArray().AsSpan().SequenceEqual(bytecode)) throw new InvalidDataException("Shader compression round trip failed.");
}
var rewrite = new PackedDescriptor();
var sources = new Dictionary<string, string>();
foreach (string file in Directory.EnumerateFiles(generated, "*.cs", SearchOption.AllDirectories))
{
    var syntax = CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot();
    int before = rewrite.SourceCount + rewrite.BytecodeCount;
    var packed = rewrite.Visit(syntax)!;
    if (rewrite.SourceCount + rewrite.BytecodeCount > before)
        sources.Add(Path.GetFileName(file), packed.ToFullString());
}
if (rewrite.SourceCount != 1 || rewrite.BytecodeCount != 1 || rewrite.UnpackedHolderCount != 1)
    throw new InvalidDataException("Unexpected ComputeSharp descriptor format; expected one source getter, bytecode getter and unpacked bytecode holder.");
// Publish only after every validation succeeds; the stamp is written last so a
// failed or interrupted export cannot be accepted by the incremental build.
foreach (var source in sources) File.WriteAllText(Path.Combine(output, source.Key), source.Value);
File.WriteAllBytes(Path.Combine(output, "LevelsShader.br"), compressed.ToArray());
string hash = Convert.ToHexString(SHA256.HashData(bytecode));
File.WriteAllText(Path.Combine(output, "LevelsShader.sha256"), hash);
File.WriteAllText(Path.Combine(output, "LevelsShader.ready"), hash);
Console.WriteLine($"Packed shader: {bytecode.Length:N0} → {compressed.Length:N0} bytes; exact round trip verified.");

// Keep the generator's metadata, effect factory and constant-buffer layout.
// Only the two bulk getters change: source is build-only; bytecode is packed.
sealed class PackedDescriptor : CSharpSyntaxRewriter
{
    public int SourceCount { get; private set; }
    public int BytecodeCount { get; private set; }
    public int UnpackedHolderCount { get; private set; }
    public override SyntaxNode? VisitClassDeclaration(ClassDeclarationSyntax node)
    {
        if (node.Identifier.ValueText == "HlslBytecodeMemoryManager" && node.Modifiers.Any(SyntaxKind.FileKeyword))
        { UnpackedHolderCount++; return null; }
        return base.VisitClassDeclaration(node);
    }
    public override SyntaxNode? VisitPropertyDeclaration(PropertyDeclarationSyntax node)
    {
        if (node.ExplicitInterfaceSpecifier?.ToString().Contains("ID2D1PixelShaderDescriptor") != true) return base.VisitPropertyDeclaration(node);
        string? expression = node.Identifier.ValueText switch
        {
            "HlslSource" => "global::System.String.Empty",
            "HlslBytecode" => "global::OkLevels.PackedShaderBytecode.Value",
            _ => null
        };
        if (expression is null) return base.VisitPropertyDeclaration(node);
        if (node.Identifier.ValueText == "HlslSource") SourceCount++; else BytecodeCount++;
        return node.WithAccessorList(null).WithExpressionBody(SyntaxFactory.ArrowExpressionClause(SyntaxFactory.ParseExpression(expression)))
            .WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken)).NormalizeWhitespace().WithTriviaFrom(node);
    }
}
