using System.Runtime.Loader;
using ChromaHue;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 2) { Console.WriteLine("Usage: HostChecks <paint.net directory> <output directory> [plugin DLL]"); return 2; }
        string installation = Path.GetFullPath(args[0]);
        AssemblyLoadContext.Default.Resolving += (_, name) =>
        {
            string file = Path.Combine(installation, name.Name + ".dll");
            return File.Exists(file) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(file) : null;
        };
        // The application ships ReadyToRun images that require its own shader-library MVIDs.
        // Plugin assemblies are normally isolated by Paint.NET; this standalone harness is not.
        foreach (string library in new[] { "ComputeSharp.Core.dll", "ComputeSharp.D2D1.dll" })
            AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(installation, library));
        if (args.Length >= 3)
        {
            string plugin = Path.GetFullPath(args[2]);
            var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(plugin);
            Console.WriteLine("Loaded plugin: " + assembly.Location);
            if (assembly.GetReferencedAssemblies().Any(a => a.Name!.StartsWith("ComputeSharp")))
                throw new Exception("Bundled plugin still depends on external ComputeSharp assemblies: " + string.Join(", ", assembly.GetReferencedAssemblies().Select(a => a.Name)));
            Console.WriteLine("Testing bundled plugin: " + plugin);
        }
        Directory.CreateDirectory(args[1]);
        return Checks.Run(Path.GetFullPath(args[1]));
    }
}
