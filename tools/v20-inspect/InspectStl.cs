using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

class InspectStl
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
    static void Main()
    {
        AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve += Resolve;
        string path = Path.Combine(bin, "Siemens.Simatic.Lang.StatementTextEditor.dll");
        Assembly asm = Assembly.ReflectionOnlyLoadFrom(path);
        Console.WriteLine("ASM " + asm.FullName);
        Type[] types;
        try { types = asm.GetTypes(); }
        catch (ReflectionTypeLoadException ex)
        {
            int n = 0;
            foreach (var le in ex.LoaderExceptions) if (le != null && n++ < 5) Console.WriteLine("LOADERR " + le.Message);
            types = ex.Types.Where(x => x != null).ToArray();
        }
        Console.WriteLine("TYPES " + types.Length);
        foreach (var t in types)
        {
            string n = t.FullName ?? t.Name;
            Console.WriteLine("TYPE " + n + " base=" + (t.BaseType == null ? "" : t.BaseType.FullName));
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                Console.WriteLine("  F " + f.FieldType + " " + f.Name);
            foreach (var p in t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                Console.WriteLine("  P " + p.PropertyType + " " + p.Name);
            foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                Console.WriteLine("  M " + m.ReturnType + " " + m.Name + "(" + string.Join(",", m.GetParameters().Select(x => x.ParameterType + " " + x.Name).ToArray()) + ")");
            foreach (var c in t.GetConstructors(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                Console.WriteLine("  C " + c.Name + "(" + string.Join(",", c.GetParameters().Select(x => x.ParameterType + " " + x.Name).ToArray()) + ")");
        }
    }
}
