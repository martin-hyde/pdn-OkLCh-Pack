using System.Runtime.CompilerServices;
using System.Runtime.Loader;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 1)
        {
            Console.WriteLine("Usage: OkTransparency.HostChecks <paint.net directory>");
            return 2;
        }

        string runtime = Path.GetFullPath(args[0]);
        AssemblyLoadContext.Default.Resolving += (_, name) =>
        {
            string file = Path.Combine(runtime, name.Name + ".dll");
            return File.Exists(file) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(file) : null;
        };
        Run();
        return 0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run()
    {
        OkTransparency.Checks.Run();
    }
}
