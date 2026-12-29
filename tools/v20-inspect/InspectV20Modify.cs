using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

class InspectV20Modify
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
    static string N(Type t) { return t == null ? "<null>" : t.FullName; }
    static string P(MethodBase m) { return string.Join(", ", m.GetParameters().Select(x => N(x.ParameterType) + " " + x.Name).ToArray()); }
    static Type[] Safe(Assembly a)
    {
        try { return a.GetTypes(); }
        catch (ReflectionTypeLoadException ex) { return ex.Types.Where(t => t != null).ToArray(); }
        catch { return new Type[0]; }
    }
    static void DumpType(Type t)
    {
        Console.WriteLine("=== " + N(t) + " base=" + N(t.BaseType) + " interface=" + t.IsInterface);
        foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            Console.WriteLine("  F " + N(f.FieldType) + " " + f.Name);
        foreach (var p in t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            Console.WriteLine("  P " + N(p.PropertyType) + " " + p.Name + (p.CanRead ? " get" : "") + (p.CanWrite ? " set" : ""));
        foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (m.Name.StartsWith("get_") || m.Name.StartsWith("set_")) continue;
            Console.WriteLine("  M " + (m.IsStatic ? "static " : "") + N(m.ReturnType) + " " + m.Name + "(" + P(m) + ")");
        }
        foreach (var e in t.GetEvents(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            Console.WriteLine("  E " + N(e.EventHandlerType) + " " + e.Name);
    }
    static void Main()
    {
        AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve += Resolve;
        string[] names = {
            "Siemens.Simatic.Lang.BlockEditorFrame.dll",
            "Siemens.Simatic.Lang.SCLEditor.dll",
            "Siemens.Simatic.Lang.SclPLLUI.dll",
            "Siemens.Simatic.Lang.SclPLL.dll",
            "Siemens.Automation.CommonServices.TextEditor.dll",
            "Siemens.Simatic.Lang.StatementTextEditor.dll",
            "Siemens.Simatic.Lang.PLInternal.dll"
        };
        var seen = new HashSet<string>();
        Type modify = null;
        Type args = null;
        Type debugMgr = null;
        foreach (var name in names)
        {
            var path = Path.Combine(bin, name);
            if (!File.Exists(path)) { Console.WriteLine("MISSING " + path); continue; }
            Assembly a;
            try { a = Assembly.ReflectionOnlyLoadFrom(path); } catch (Exception ex) { Console.WriteLine("LOADFAIL " + name + " " + ex.Message); continue; }
            var ts = Safe(a);
            Console.WriteLine("ASSEMBLY " + name + " types=" + ts.Length);
            foreach (var t in ts)
            {
                var tn = N(t);
                if (tn.IndexOf("Modify", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    tn.IndexOf("DebugManager", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    tn.IndexOf("ToggleAndModify", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (seen.Add(tn)) DumpType(t);
                }
                if (tn == "Siemens.Simatic.PlcLanguages.BlockEditorFrame.IModifyOperand") modify = t;
                if (tn == "Siemens.Simatic.PlcLanguages.BlockEditorFrame.ModifyDebugValueArgs") args = t;
                if (tn == "Siemens.Simatic.PlcLanguages.BlockEditorFrame.Controls.IECPLTextEditor.DebugSupport.DebugManager") debugMgr = t;
            }
        }
        Console.WriteLine("######## TARGET TYPES ########");
        if (modify != null) DumpType(modify); else Console.WriteLine("IModifyOperand NOT FOUND");
        if (args != null) DumpType(args); else Console.WriteLine("ModifyDebugValueArgs NOT FOUND");
        if (debugMgr != null) DumpType(debugMgr); else Console.WriteLine("DebugManager NOT FOUND");
        if (modify != null)
        {
            Console.WriteLine("######## IModifyOperand IMPLEMENTERS ########");
            foreach (var name in names)
            {
                var path = Path.Combine(bin, name);
                if (!File.Exists(path)) continue;
                Assembly a;
                try { a = Assembly.ReflectionOnlyLoadFrom(path); } catch { continue; }
                foreach (var t in Safe(a))
                {
                    try
                    {
                        if (t.GetInterfaces().Contains(modify) || t == modify || (t.BaseType != null && t.BaseType.GetInterfaces().Contains(modify)))
                            DumpType(t);
                    }
                    catch { }
                }
            }
        }
    }
}
