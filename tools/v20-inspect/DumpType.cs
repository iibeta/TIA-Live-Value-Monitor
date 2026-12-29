using System;
using System.IO;
using System.Linq;
using System.Reflection;

class DumpType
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
        catch { return null; }
    }
    static void Main(string[] args)
    {
        AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve += Resolve;
        string path = Path.Combine(bin, "Siemens.Automation.CommonServices.TextEditor.dll");
        if (args.Length > 0 && args[0].EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            path = args[0];
            args = args.Skip(1).ToArray();
        }
        Assembly asm = Assembly.ReflectionOnlyLoadFrom(path);
        Type[] types;
        try { types = asm.GetTypes(); }
        catch (ReflectionTypeLoadException ex)
        {
            types = ex.Types.Where(t => t != null).ToArray();
            Console.WriteLine("LOADER " + ex.Message);
            foreach (var le in ex.LoaderExceptions.Take(5)) if (le != null) Console.WriteLine("  LOADER-DETAIL " + le.Message);
        }
        foreach (var t in types)
        {
            var n = t.FullName ?? t.Name;
            bool match = args.Length == 0 || args.Any(a => n.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0);
            if (!match) continue;
            Console.WriteLine("TYPE " + n + " base=" + (t.BaseType == null ? "" : t.BaseType.FullName));
            foreach (var c in t.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                Console.WriteLine("  CTOR (" + string.Join(", ", c.GetParameters().Select(p => p.ParameterType.FullName + " " + p.Name)) + ")");
            foreach (var nt in t.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                Console.WriteLine("  NESTED " + nt.FullName + " enum=" + nt.IsEnum);
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                Console.WriteLine("  FIELD " + f.FieldType.FullName + " " + f.Name);
            foreach (var p in t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                Console.WriteLine("  PROP " + p.PropertyType.FullName + " " + p.Name);
            foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                Console.WriteLine("  METHOD " + m.ReturnType.FullName + " " + m.Name + "(" + string.Join(", ", m.GetParameters().Select(p => p.ParameterType.FullName + " " + p.Name)) + ")");
        }
    }
}
