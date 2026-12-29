using System;
using System.IO;
using System.Linq;
using System.Reflection;

class InspectV20DM
{
    static string bin = @"D:\Program Files\Siemens\Automation\Portal V20\bin";
    static Assembly Resolve(object s, ResolveEventArgs e)
    {
        try { var p = Path.Combine(bin, new AssemblyName(e.Name).Name + ".dll"); if (File.Exists(p)) return Assembly.ReflectionOnlyLoadFrom(p); return Assembly.ReflectionOnlyLoad(e.Name); }
        catch { return null; }
    }
    static string N(Type t) { return t == null ? "<null>" : t.FullName; }
    static void Dump(Type t)
    {
        Console.WriteLine("=== " + N(t) + " base=" + N(t.BaseType));
        foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            Console.WriteLine("  F " + N(f.FieldType) + " " + f.Name);
        foreach (var p in t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            Console.WriteLine("  P " + N(p.PropertyType) + " " + p.Name);
        foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (m.Name.StartsWith("get_") || m.Name.StartsWith("set_")) continue;
            Console.WriteLine("  M " + N(m.ReturnType) + " " + m.Name + "(" + string.Join(", ", m.GetParameters().Select(x => N(x.ParameterType) + " " + x.Name).ToArray()) + ")");
        }
    }
    static void Main()
    {
        AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve += Resolve;
        var a = Assembly.ReflectionOnlyLoadFrom(Path.Combine(bin, "Siemens.Simatic.Lang.BlockEditorFrame.dll"));
        Type[] ts; try { ts = a.GetTypes(); } catch (ReflectionTypeLoadException ex) { ts = ex.Types.Where(x => x != null).ToArray(); }
        foreach (var t in ts)
        {
            var n = N(t);
            if (n.IndexOf("IECPLTextEditor.DebugSupport", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("DebugValueContainer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("DebugValueProxy", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Console.WriteLine("NAME " + n);
            }
        }
        foreach (var t in ts)
        {
            var n = N(t);
            if (n == "Siemens.Simatic.PlcLanguages.BlockEditorFrame.Controls.IECPLTextEditor.DebugSupport.DebugManager" ||
                n.IndexOf("IECPLTextEditor.DebugSupport.DebugValue", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                try { Dump(t); } catch (Exception ex) { Console.WriteLine("ERR " + ex.Message); }
            }
        }
    }
}
