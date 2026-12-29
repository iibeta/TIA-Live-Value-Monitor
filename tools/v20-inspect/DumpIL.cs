using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

class DumpIL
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
    static string M(MethodBase m) { return m == null ? "<null>" : N(m.DeclaringType) + "." + m.Name + "(" + string.Join(",", m.GetParameters().Select(p => N(p.ParameterType)).ToArray()) + ")"; }
    static readonly Dictionary<short, OpCode> ops = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)).ToDictionary(o => o.Value);
    static int ReadInt32(byte[] b, int p) { return BitConverter.ToInt32(b, p); }
    static object ResolveToken(Module mod, int tok)
    {
        try
        {
            var m = mod.ResolveMember(tok, Type.EmptyTypes, null);
            if (m is MethodBase) return M((MethodBase)m) + " [0x" + tok.ToString("X8") + "]";
            if (m is FieldInfo) return N(((FieldInfo)m).DeclaringType) + "." + ((FieldInfo)m).Name + " [0x" + tok.ToString("X8") + "]";
            if (m is Type) return N((Type)m) + " [0x" + tok.ToString("X8") + "]";
            return m.ToString() + " [0x" + tok.ToString("X8") + "]";
        }
        catch (Exception ex) { return "<tok 0x" + tok.ToString("X8") + " " + ex.Message + ">"; }
    }
    static void Dump(MethodBase mb)
    {
        Console.WriteLine("=== METHOD " + M(mb) + " static=" + mb.IsStatic + " attrs=" + mb.Attributes);
        var body = mb.GetMethodBody();
        if (body == null) { Console.WriteLine("  <no body>"); return; }
        Console.WriteLine("  locals=" + string.Join(", ", body.LocalVariables.Select(l => l.LocalIndex + ":" + N(l.LocalType)).ToArray()));
        var il = body.GetILAsByteArray();
        var mod = mb.Module;
        int p = 0;
        while (p < il.Length)
        {
            int off = p;
            short v = il[p++];
            if (v == 0xFE) { v = (short)(0xFE00 | il[p++]); }
            OpCode op;
            if (!ops.TryGetValue(v, out op)) { Console.WriteLine("  " + off.ToString("X4") + ": <unknown " + v.ToString("X") + ">"); break; }
            string arg = "";
            switch (op.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineI: arg = ((sbyte)il[p++]).ToString(); break;
                case OperandType.InlineI: arg = ReadInt32(il, p).ToString(); p += 4; break;
                case OperandType.InlineI8: arg = BitConverter.ToInt64(il, p).ToString(); p += 8; break;
                case OperandType.ShortInlineR: arg = BitConverter.ToSingle(il, p).ToString(); p += 4; break;
                case OperandType.InlineR: arg = BitConverter.ToDouble(il, p).ToString(); p += 8; break;
                case OperandType.ShortInlineBrTarget: { int d = (sbyte)il[p++]; arg = "IL_" + (p + d).ToString("X4"); break; }
                case OperandType.InlineBrTarget: { int d = ReadInt32(il, p); p += 4; arg = "IL_" + (p + d).ToString("X4"); break; }
                case OperandType.ShortInlineVar: arg = il[p++].ToString(); break;
                case OperandType.InlineVar: arg = BitConverter.ToUInt16(il, p).ToString(); p += 2; break;
                case OperandType.InlineString: { int tok = ReadInt32(il, p); p += 4; try { arg = "\"" + mod.ResolveString(tok) + "\""; } catch (Exception ex) { arg = "<str 0x" + tok.ToString("X8") + " " + ex.Message + ">"; } break; }
                case OperandType.InlineField:
                case OperandType.InlineMethod:
                case OperandType.InlineType:
                case OperandType.InlineTok:
                case OperandType.InlineSig:
                    { int tok = ReadInt32(il, p); p += 4; arg = Convert.ToString(ResolveToken(mod, tok)); break; }
                case OperandType.InlineSwitch:
                    { int n = ReadInt32(il, p); p += 4; var ts = new List<string>(); for (int i = 0; i < n; i++) { int d = ReadInt32(il, p); p += 4; ts.Add("IL_" + (p + d).ToString("X4")); } arg = string.Join(",", ts.ToArray()); break; }
            }
            Console.WriteLine("  IL_" + off.ToString("X4") + ": " + op.Name + (arg == "" ? "" : " " + arg));
        }
    }
    static void Main(string[] args)
    {
        AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve += Resolve;
        if (args.Length < 2) { Console.WriteLine("usage: asm url-pattern method-pattern..."); return; }
        var asm = Assembly.ReflectionOnlyLoadFrom(Path.Combine(bin, args[0]));
        Type[] ts; try { ts = asm.GetTypes(); } catch (ReflectionTypeLoadException ex) { ts = ex.Types.Where(t => t != null).ToArray(); }
        for (int i = 1; i < args.Length; i++)
        {
            var pat = args[i];
            var parts = pat.Split('|');
            var typePat = parts[0]; var methPat = parts.Length > 1 ? parts[1] : "";
            foreach (var t in ts)
            {
                var tn = N(t);
                if (tn.IndexOf(typePat, StringComparison.OrdinalIgnoreCase) < 0) continue;
                foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (methPat == "" || m.Name.IndexOf(methPat, StringComparison.OrdinalIgnoreCase) >= 0)
                        Dump(m);
                }
            }
        }
    }
}
