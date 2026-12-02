using System.Runtime.CompilerServices;
using System.Runtime.Loader;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 2) { Console.WriteLine("Usage: HostChecks <paint.net directory> <artifact directory>"); return 2; }
        string runtime = Path.GetFullPath(args[0]);
        AssemblyLoadContext.Default.Resolving += (_, name) =>
        {
            string file = Path.Combine(runtime, name.Name + ".dll");
            return File.Exists(file) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(file) : null;
        };
        Directory.CreateDirectory(args[1]);
        return Run(Path.GetFullPath(args[1]));
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run(string output) => LightnessContrast.HostChecks.Run(output);
}
