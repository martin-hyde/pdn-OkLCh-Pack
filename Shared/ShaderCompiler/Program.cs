using System.IO.Compression;
using System.Security.Cryptography;
using ComputeSharp.D2D1.Interop;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

if (args.Length != 3) throw new ArgumentException("Expected shader type, output directory and generated-source directory.");
string shader = args[0], output = Path.GetFullPath(args[1]), generated = Path.GetFullPath(args[2]);

// Keep FXC's complete bytecode, including its linking data, byte for byte.
if (typeof(PackedShader).FullName != shader) throw new ArgumentException($"Unexpected shader: {shader}");
byte[] bytecode = D2D1PixelShader.LoadBytecode<PackedShader>().ToArray();
using var compressed = new MemoryStream();
using (var brotli = new BrotliStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true)) brotli.Write(bytecode);
using (var verify = new BrotliStream(new MemoryStream(compressed.ToArray()), CompressionMode.Decompress))
using (var unpacked = new MemoryStream())
{
    verify.CopyTo(unpacked);
    if (!unpacked.ToArray().AsSpan().SequenceEqual(bytecode)) throw new InvalidDataException("Shader compression round trip failed.");
}
string descriptor = Directory.EnumerateFiles(generated, shader + ".g.cs", SearchOption.AllDirectories).Single();
var rewrite = new PackedDescriptor();
var syntax = CSharpSyntaxTree.ParseText(File.ReadAllText(descriptor)).GetRoot();
var packed = rewrite.Visit(syntax)!;
if (rewrite.SourceCount != 1 || rewrite.BytecodeCount != 1 || rewrite.UnpackedHolderCount != 1)
    throw new InvalidDataException("Unexpected ComputeSharp descriptor format; expected one source getter, bytecode getter and unpacked bytecode holder.");
if (packed.ContainsDiagnostics) throw new InvalidDataException("Rewritten shader descriptor contains syntax errors.");

// Publish only after every validation succeeds; the stamp is written last so a
// failed or interrupted export cannot be accepted by the incremental build.
Directory.CreateDirectory(output);
File.WriteAllText(Path.Combine(output, "Shader.g.cs"), packed.ToFullString());
File.WriteAllBytes(Path.Combine(output, "Shader.br"), compressed.ToArray());
string hash = Convert.ToHexString(SHA256.HashData(bytecode));
File.WriteAllText(Path.Combine(output, "Shader.sha256"), hash);
File.WriteAllText(Path.Combine(output, "Shader.ready"), hash);
Console.WriteLine($"Packed {shader}: {bytecode.Length:N0} → {compressed.Length:N0} bytes; exact round trip verified.");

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
            "HlslBytecode" => "global::PerceptualColor.PackedShaderBytecode.Value",
            _ => null
        };
        if (expression is null) return base.VisitPropertyDeclaration(node);
        if (node.Identifier.ValueText == "HlslSource") SourceCount++; else BytecodeCount++;
        return node.WithAccessorList(null).WithExpressionBody(SyntaxFactory.ArrowExpressionClause(SyntaxFactory.ParseExpression(expression)))
            .WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken)).NormalizeWhitespace().WithTriviaFrom(node);
    }
}
