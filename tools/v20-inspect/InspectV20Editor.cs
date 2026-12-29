using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

class InspectV20Editor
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

    static void DumpType(Type t)
    {
        Console.WriteLine("=== " + (t.FullName ?? t.Name) + " base=" + (t.BaseType == null ? "" : t.BaseType.FullName));
        foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            Console.WriteLine("  F " + f.FieldType + " " + f.Name);
        foreach (var p in t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            Console.WriteLine("  P " + p.PropertyType + " " + p.Name);
        foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            var n = m.Name;
            if (n.IndexOf("Draw", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Caret", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Position", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Virtual", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Debug", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Monitor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Value", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Scroll", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Visible", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Line", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("RC", StringComparison.OrdinalIgnoreCase) >= 0)
                Console.WriteLine("  M " + m.ReturnType + " " + m.Name + "(" + string.Join(", ", m.GetParameters().Select(x => x.ParameterType + " " + x.Name).ToArray()) + ")");
        }
    }

    static void Main(string[] args)
    {
        AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve += Resolve;
        string path = args.Length > 0 ? args[0] : Path.Combine(bin, "Siemens.Automation.CommonServices.TextEditor.dll");
        Assembly asm;
        try { asm = Assembly.ReflectionOnlyLoadFrom(path); }
        catch (Exception ex) { Console.WriteLine("LOAD FAIL " + ex); return; }
        Console.WriteLine("ASM " + asm.FullName);
        Type[] types;
        try { types = asm.GetTypes(); }
        catch (ReflectionTypeLoadException ex)
        {
            Console.WriteLine("LOADER " + ex.Message);
            foreach (var le in ex.LoaderExceptions) if (le != null) Console.WriteLine("  " + le.Message);
            types = ex.Types.Where(x => x != null).ToArray();
        }
        string[] want = {
            "Siemens.Automation.CommonServices.TextEditor.PLITextView",
            "Siemens.Automation.CommonServices.TextEditor.View.EditOverlay",
            "Siemens.Automation.CommonServices.TextEditor.View.PLICaretHandler",
            "Siemens.Automation.CommonServices.TextEditor.Tree.PLITree",
            "Siemens.Automation.CommonServices.TextEditor.View.OverlayBase"
        };
        foreach (var t in types)
        {
            var n = t.FullName ?? t.Name;
            if (n.IndexOf("Debug", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Monitor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Value", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("PLITextView", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("PLICaretHandler", StringComparison.OrdinalIgnoreCase) >= 0)
                Console.WriteLine("NAME " + n + " base=" + (t.BaseType == null ? "" : t.BaseType.FullName));
        }
        foreach (var w in want)
        {
            var t = asm.GetType(w, false);
            if (t != null) DumpType(t);
        }
    }
}
