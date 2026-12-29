using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

class InspectV20
{
    static string bin = @"D:\Program Files\Siemens\Automation\Portal V20\bin";
    static Assembly Resolve(object s, ResolveEventArgs e)
    {
        try
        {
            var n = new AssemblyName(e.Name).Name + ".dll";
            var p = Path.Combine(bin, n);
            if (File.Exists(p)) return Assembly.ReflectionOnlyLoadFrom(p);
            return Assembly.ReflectionOnlyLoad(e.Name);
        }
        catch { }
        return null;
    }
    static void Main(string[] args)
    {
        ResolveEventHandler h = Resolve;
        AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve += h;
        string path = args.Length > 0 ? args[0] : Path.Combine(bin, "Siemens.Automation.CommonServices.TextEditor.dll");
        Assembly asm = Assembly.ReflectionOnlyLoadFrom(path);
        Console.WriteLine("ASM " + asm.FullName);
        Type[] types;
        try { types = asm.GetTypes(); }
        catch (ReflectionTypeLoadException ex)
        {
            Console.WriteLine("LOADER: " + ex.Message);
            int n = 0;
            foreach (var le in ex.LoaderExceptions)
            {
                if (le != null && n++ < 8) Console.WriteLine("  " + le.Message);
            }
            types = ex.Types.Where(x => x != null).ToArray();
            Console.WriteLine("PARTIAL TYPES " + types.Length);
        }
        foreach (var t in types)
        {
            var n = t.FullName ?? t.Name;
            if (n.IndexOf("Debug", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Monitor", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Value", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("ViewLogic", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Tree", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Overlay", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Console.WriteLine("TYPE " + n + " base=" + (t.BaseType == null ? "" : t.BaseType.FullName));
                if (n.IndexOf("DebugValue", StringComparison.OrdinalIgnoreCase) >= 0 || n.EndsWith(".PLIViewLogic") || n.EndsWith(".PLIDebugManager") || n.EndsWith(".DebugManager") || n.EndsWith(".DebugValueContainer") || n.EndsWith(".PLITree") || n.EndsWith(".PLIOverlayManager"))
                {
                    foreach (var f in t.GetFields(BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly))
                        Console.WriteLine("  F " + f.FieldType + " " + f.Name);
                    foreach (var p in t.GetProperties(BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly))
                        Console.WriteLine("  P " + p.PropertyType + " " + p.Name);
                }
            }
        }
    }
}
