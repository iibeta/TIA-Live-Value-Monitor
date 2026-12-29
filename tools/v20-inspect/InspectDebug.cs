using System;
using System.IO;
using System.Linq;
using System.Reflection;

class InspectDebug
{
    static string bin = @"D:\Program Files\Siemens\Automation\Portal V20\bin";
    static Assembly Resolve(object s, ResolveEventArgs e)
    {
        try
        {
            string n = new AssemblyName(e.Name).Name + ".dll";
            string p = Path.Combine(bin, n);
            if (File.Exists(p)) return Assembly.ReflectionOnlyLoadFrom(p);
            return Assembly.ReflectionOnlyLoad(e.Name);
        }
        catch { return null; }
    }
    static void Main()
    {
        AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve += Resolve;
        Assembly asm = Assembly.ReflectionOnlyLoadFrom(Path.Combine(bin, "Siemens.Simatic.Lang.BlockEditorFrame.dll"));
        Console.WriteLine("ASM " + asm.FullName);
        Type[] types;
        try { types = asm.GetTypes(); }
        catch (ReflectionTypeLoadException ex)
        {
            foreach (var le in ex.LoaderExceptions) if (le != null) Console.WriteLine("LOADERR " + le.Message);
            types = ex.Types.Where(x => x != null).ToArray();
        }
        foreach (var t in types)
        {
            string n = t.FullName ?? t.Name;
            if (n.IndexOf("DebugManager", StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("DebugJob", StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("DebugRow", StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("ITEDebugItem", StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("IDebugJob", StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("DebugItemsAll", StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("DebugElement", StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("DebugItem", StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("ITEDebugElement", StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("ITEDebugItem", StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("SCLDebugItem", StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("DebugValueCollector", StringComparison.OrdinalIgnoreCase) < 0 &&
                n.IndexOf("DebugValueContainer", StringComparison.OrdinalIgnoreCase) < 0) continue;
            Console.WriteLine("=== " + n + " base=" + (t.BaseType == null ? "" : t.BaseType.FullName) + (t.IsInterface ? " [interface]" : ""));
            foreach (var c in t.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                Console.WriteLine("  C " + string.Join(", ", c.GetParameters().Select(p => p.ParameterType.ToString() + " " + p.Name).ToArray()));
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                Console.WriteLine("  F " + f.FieldType + " " + f.Name);
            foreach (var p in t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                Console.WriteLine("  P " + p.PropertyType + " " + p.Name);
            foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                Console.WriteLine("  M " + m.ReturnType + " " + m.Name + "(" + string.Join(", ", m.GetParameters().Select(x => x.ParameterType + " " + x.Name).ToArray()) + ")");
        }
    }
}
