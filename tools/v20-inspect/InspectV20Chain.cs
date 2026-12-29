using System;
using System.Linq;
using System.Reflection;
using System.IO;
using System.Collections.Generic;

class InspectV20Chain
{
    static string bin = @"D:\Program Files\Siemens\Automation\Portal V20\bin";
    static Assembly Resolve(object s, ResolveEventArgs e)
    {
        try { var p = Path.Combine(bin, new AssemblyName(e.Name).Name + ".dll"); if (File.Exists(p)) return Assembly.ReflectionOnlyLoadFrom(p); return Assembly.ReflectionOnlyLoad(e.Name); }
        catch { return null; }
    }
    static string N(Type t) { return t == null ? "<null>" : t.FullName; }
    static void Dump(string asmName, string typeName)
    {
        try
        {
            var a = Assembly.ReflectionOnlyLoadFrom(Path.Combine(bin, asmName));
            var t = a.GetType(typeName, false);
            if (t == null) { Console.WriteLine("NOTFOUND " + typeName); return; }
            for (var c = t; c != null; c = c.BaseType)
            {
                Console.WriteLine("=== " + N(c) + " base=" + N(c.BaseType));
                foreach (var f in c.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    Console.WriteLine("  F " + N(f.FieldType) + " " + f.Name);
                foreach (var p in c.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    Console.WriteLine("  P " + N(p.PropertyType) + " " + p.Name);
                if (c == typeof(object)) break;
            }
        }
        catch (Exception ex) { Console.WriteLine("ERR " + typeName + " " + ex); }
    }
    static void Main()
    {
        AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve += Resolve;
        Dump("Siemens.Simatic.Lang.BlockEditorFrame.dll", "Siemens.Simatic.PlcLanguages.BlockEditorFrame.Controls.IECPLTextEditor.IECPLTextEditor");
        Dump("Siemens.Simatic.Lang.SCLEditor.dll", "Siemens.Simatic.PlcLanguages.SCLEditor.SCLControl.SCLLanguageControl");
        Dump("Siemens.Simatic.Lang.SclPLLUI.dll", "Siemens.Simatic.PlcLanguages.SclPLL.SclPLLUI");
        Dump("Siemens.Simatic.Lang.BlockEditorFrame.dll", "Siemens.Simatic.PlcLanguages.BlockEditorFrame.AbstractUIControlWindowlessLayoutable");
        // scan BlockEditorFrame and SCLEditor for debug/textview references
        foreach (var asmName in new[] { "Siemens.Simatic.Lang.BlockEditorFrame.dll", "Siemens.Simatic.Lang.SCLEditor.dll", "Siemens.Simatic.Lang.SclPLLUI.dll", "Siemens.Simatic.Lang.SclPLL.dll" })
        {
            Console.WriteLine("##### SCAN " + asmName);
            var a = Assembly.ReflectionOnlyLoadFrom(Path.Combine(bin, asmName));
            Type[] ts; try { ts = a.GetTypes(); } catch (ReflectionTypeLoadException ex) { ts = ex.Types.Where(x => x != null).ToArray(); }
            foreach (var t in ts)
            {
                try
                {
                    var fields = t.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                        .Where(f => f.Name.IndexOf("DebugManager", StringComparison.OrdinalIgnoreCase) >= 0 || f.Name.IndexOf("TextView", StringComparison.OrdinalIgnoreCase) >= 0 || f.Name.IndexOf("DebugUnit", StringComparison.OrdinalIgnoreCase) >= 0 || f.Name.IndexOf("DebugValueStorage", StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
                    var props = t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                        .Where(p => p.Name.IndexOf("DebugManager", StringComparison.OrdinalIgnoreCase) >= 0 || p.Name.IndexOf("TextView", StringComparison.OrdinalIgnoreCase) >= 0 || p.Name.IndexOf("DebugUnit", StringComparison.OrdinalIgnoreCase) >= 0 || p.Name.IndexOf("DebugValueStorage", StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
                    if (fields.Length + props.Length > 0)
                    {
                        Console.WriteLine("TYPE " + N(t));
                        foreach (var f in fields) Console.WriteLine("  F " + N(f.FieldType) + " " + f.Name);
                        foreach (var p in props) Console.WriteLine("  P " + N(p.PropertyType) + " " + p.Name);
                    }
                }
                catch { }
            }
        }
    }
}
