using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

class InspectV20Debug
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
    static string Params(MethodBase m)
    {
        return string.Join(", ", m.GetParameters().Select(x => N(x.ParameterType) + " " + x.Name).ToArray());
    }
    static void DumpType(Type t)
    {
        Console.WriteLine("=== " + N(t) + " base=" + N(t.BaseType));
        foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            Console.WriteLine("  F " + N(f.FieldType) + " " + f.Name);
        foreach (var p in t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            Console.WriteLine("  P " + N(p.PropertyType) + " " + p.Name);
        foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            var n = m.Name;
            if (n.StartsWith("get_") || n.StartsWith("set_")) continue;
            if (n.IndexOf("Debug", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Monitor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Value", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Snapshot", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Draw", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Visible", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Node", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Position", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("RC", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("PX", StringComparison.OrdinalIgnoreCase) >= 0)
                Console.WriteLine("  M " + N(m.ReturnType) + " " + m.Name + "(" + Params(m) + ")");
        }
    }
    static Type[] SafeTypes(Assembly a, out string err)
    {
        err = "";
        try { return a.GetTypes(); }
        catch (ReflectionTypeLoadException ex)
        {
            err = ex.Message;
            return ex.Types.Where(x => x != null).ToArray();
        }
        catch (Exception ex) { err = ex.Message; return new Type[0]; }
    }
    static void Main()
    {
        AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve += Resolve;
        string[] names = {
            "Siemens.Automation.CommonServices.TextEditor.dll",
            "Siemens.Simatic.Lang.SCLEditor.dll",
            "Siemens.Simatic.Lang.SclPLLUI.dll",
            "Siemens.Simatic.Lang.StatementTextEditor.dll",
            "Siemens.Automation.CommonServices.dll",
            "Siemens.Automation.CommonServices.Internal.dll",
            "Siemens.Simatic.Lang.Debug.Interfaces.dll",
            "Siemens.Simatic.Lang.BlockLogic.DebugInfo.dll",
            "Siemens.Simatic.Lang.BlockLogic.DebugInfo.Impl.dll",
            "Siemens.Automation.Openness.AddIn.DebugProvider.dll"
        };
        var all = new Dictionary<string, Type[]>();
        foreach (var name in names)
        {
            var path = Path.Combine(bin, name);
            if (!File.Exists(path)) { Console.WriteLine("MISSING " + path); continue; }
            Assembly a;
            try { a = Assembly.ReflectionOnlyLoadFrom(path); } catch (Exception ex) { Console.WriteLine("LOADFAIL " + name + " " + ex.Message); continue; }
            string err;
            var types = SafeTypes(a, out err);
            all[name] = types;
            Console.WriteLine("ASSEMBLY " + name + " types=" + types.Length + (err == "" ? "" : " (" + err + ")"));
            foreach (var t in types)
            {
                var tn = N(t);
                bool nameHit = tn.IndexOf("Debug", StringComparison.OrdinalIgnoreCase) >= 0 || tn.IndexOf("Monitor", StringComparison.OrdinalIgnoreCase) >= 0 || tn.IndexOf("ValueContainer", StringComparison.OrdinalIgnoreCase) >= 0;
                bool memberHit = false;
                try
                {
                    memberHit = t.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Any(f => f.Name.IndexOf("DebugManager", StringComparison.OrdinalIgnoreCase) >= 0 || f.Name.IndexOf("DebugValue", StringComparison.OrdinalIgnoreCase) >= 0 || f.Name.IndexOf("m_Debug", StringComparison.OrdinalIgnoreCase) >= 0) ||
                                t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Any(p => p.Name.IndexOf("DebugManager", StringComparison.OrdinalIgnoreCase) >= 0 || p.Name.IndexOf("DebugValue", StringComparison.OrdinalIgnoreCase) >= 0 || p.Name.IndexOf("DebugInfo", StringComparison.OrdinalIgnoreCase) >= 0);
                }
                catch { }
                if (nameHit || memberHit)
                {
                    Console.WriteLine("  HIT " + tn + (nameHit ? " [name]" : "") + (memberHit ? " [member]" : ""));
                    if (memberHit || tn.IndexOf("DebugManager", StringComparison.OrdinalIgnoreCase) >= 0 || tn.IndexOf("DebugValue", StringComparison.OrdinalIgnoreCase) >= 0 || tn.IndexOf("DebugContainer", StringComparison.OrdinalIgnoreCase) >= 0)
                        DumpType(t);
                }
            }
        }
        Console.WriteLine("######## KEY TYPES ########");
        var ed = all.ContainsKey("Siemens.Automation.CommonServices.TextEditor.dll") ? all["Siemens.Automation.CommonServices.TextEditor.dll"] : new Type[0];
        foreach (var t in ed)
        {
            var tn = N(t);
            if (tn == "Siemens.Automation.CommonServices.TextEditor.ViewLogic.PLIViewLogic" ||
                tn == "Siemens.Automation.CommonServices.TextEditor.Tree.PLITree" ||
                tn == "Siemens.Automation.CommonServices.TextEditor.View.EditOverlay" ||
                tn == "Siemens.Automation.CommonServices.TextEditor.View.PLICaretHandler" ||
                tn == "Siemens.Automation.CommonServices.TextEditor.PLITextView")
                DumpType(t);
        }
        Console.WriteLine("######## ALL TYPES WITH Debug/Monitor MEMBERS IN TEXTEDITOR ########");
        foreach (var t in ed)
        {
            try
            {
                var members = new List<string>();
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (f.Name.IndexOf("Debug", StringComparison.OrdinalIgnoreCase) >= 0 || f.Name.IndexOf("Monitor", StringComparison.OrdinalIgnoreCase) >= 0 || f.Name.IndexOf("ValueCont", StringComparison.OrdinalIgnoreCase) >= 0)
                        members.Add("F " + N(f.FieldType) + " " + f.Name);
                foreach (var p in t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (p.Name.IndexOf("Debug", StringComparison.OrdinalIgnoreCase) >= 0 || p.Name.IndexOf("Monitor", StringComparison.OrdinalIgnoreCase) >= 0 || p.Name.IndexOf("ValueCont", StringComparison.OrdinalIgnoreCase) >= 0)
                        members.Add("P " + N(p.PropertyType) + " " + p.Name);
                if (members.Count > 0)
                {
                    Console.WriteLine("TYPE " + N(t));
                    foreach (var s in members) Console.WriteLine("  " + s);
                }
            }
            catch { }
        }
    }
}
