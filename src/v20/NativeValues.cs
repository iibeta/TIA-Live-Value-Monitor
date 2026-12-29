using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace TiaStMonitor.V20
{
    internal static class NativeValues
    {
        public static bool TryRead(object debugManager, int uid, out string raw, out string kind)
        {
            raw = null; kind = "";
            object container = NativeReflection.Field(debugManager, "m_DebugValueContainer");
            IDictionary outer = NativeReflection.Field(container, "m_DebugValues") as IDictionary;
            if (outer == null || !outer.Contains(uid)) return false;
            IDictionary inner = outer[uid] as IDictionary;
            if (inner == null) return false;
            foreach (object proxy in inner.Values)
            {
                if (proxy == null) continue;
                object valid = NativeReflection.Prop(proxy, "StatusValid");
                if (!(valid is bool) || !(bool)valid) continue;
                string s = NativeReflection.Prop(proxy, "OutputString") as string;
                if (s == null) continue;
                object ageObj = NativeReflection.Prop(proxy, "Age");
                if (ageObj != null)
                {
                    int age;
                    try { age = Convert.ToInt32(ageObj); } catch { continue; }
                    if (age < 0 || age > 1) continue;
                }
                object dt = NativeReflection.Prop(proxy, "DataType");
                kind = dt == null ? "" : dt.ToString();
                raw = s;
                return true;
            }
            return false;
        }

        // Indexed array occurrences publish under the enclosing SCLExpression UId
        // in TIA's debug container, not the symbol's own UId.
        public static bool TryReadArray(object debugManager, object node, out string raw, out string kind)
        {
            raw = null; kind = "";
            string tip = Convert.ToString(NativeReflection.Prop(node, "ToolTipText"));
            string symbol = Convert.ToString(NativeReflection.Prop(node, "Symbol"));
            if ((tip == null || !tip.StartsWith("Array[", StringComparison.OrdinalIgnoreCase))
                && (symbol == null || symbol.IndexOf("Type=Array[", StringComparison.OrdinalIgnoreCase) < 0))
                return false;
            object indexExpression = NativeReflection.Prop(node, "Parent");
            object valueExpression = indexExpression == null ? null : NativeReflection.Prop(indexExpression, "Parent");
            object ownerUid = valueExpression == null ? null : NativeReflection.Prop(valueExpression, "UId");
            if (ownerUid == null) return false;
            return TryRead(debugManager, Convert.ToInt32(ownerUid, CultureInfo.InvariantCulture), out raw, out kind);
        }

        public static string FailureReason(object debugManager, int uid)
        {
            try
            {
                object container = NativeReflection.Field(debugManager, "m_DebugValueContainer");
                if (container == null) return "container=null";
                IDictionary outer = NativeReflection.Field(container, "m_DebugValues") as IDictionary;
                if (outer == null) return "outer=null";
                if (!outer.Contains(uid)) return "uid-missing";
                object slot = outer[uid];
                IDictionary inner = slot as IDictionary;
                if (inner == null) return "inner=null";
                if (inner.Count == 0) return "inner=empty";
                foreach (object proxy in inner.Values)
                {
                    if (proxy == null) return "proxy=null";
                    return "proxy valid=" + NativeReflection.Prop(proxy, "StatusValid")
                        + " age=" + NativeReflection.Prop(proxy, "Age")
                        + " kind=" + NativeReflection.Prop(proxy, "DataType");
                }
                return "no-proxy";
            }
            catch (Exception ex) { return "probe-error=" + ex.GetType().Name; }
        }

        public static string Diag(object debugManager, object node, int uid)
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                object container = NativeReflection.Field(debugManager, "m_DebugValueContainer");
                IDictionary outer = NativeReflection.Field(container, "m_DebugValues") as IDictionary;
                sb.Append("outerCount=" + (outer == null ? -1 : outer.Count) + " outerKeys=");
                if (outer != null)
                {
                    int n = 0;
                    foreach (object key in outer.Keys) { if (n++ > 0) sb.Append(','); sb.Append(key); if (n >= 12) break; }
                }
                object nodes = NativeReflection.Call(debugManager, "GetDebugNodes");
                if (nodes is IDictionary)
                {
                    IDictionary d = (IDictionary)nodes;
                    sb.Append(" debugNodes=" + d.Count + " nodeKeys=");
                    int n = 0;
                    foreach (object key in d.Keys) { if (n++ > 0) sb.Append(','); sb.Append(key); if (n >= 12) break; }
                    if (uid >= 0 && d.Contains(uid))
                    {
                        object el = d[uid];
                        sb.Append(" nodeValType=" + (el == null ? "null" : el.GetType().FullName));
                        foreach (string pn in new string[] { "UId", "Uid", "DebugUId", "Text", "DebugValue" })
                        {
                            object v = NativeReflection.Prop(el, pn);
                            if (v != null) sb.Append(" " + pn + "=" + v);
                        }
                    }
                }
                object parent = NativeReflection.Prop(node, "Parent");
                object grand = parent == null ? null : NativeReflection.Prop(parent, "Parent");
                sb.Append(" parentUid=" + (parent == null ? "null" : Convert.ToString(NativeReflection.Prop(parent, "UId")))
                    + " grandUid=" + (grand == null ? "null" : Convert.ToString(NativeReflection.Prop(grand, "UId"))));
                object items = NativeReflection.Call(debugManager, "DebugItemsAll");
                IEnumerable list = items as IEnumerable;
                if (list != null)
                {
                    int i = 0;
                    sb.Append(" items=[");
                    foreach (object it in list)
                    {
                        if (i++ > 8) break;
                        object inode = NativeReflection.Prop(it, "Node");
                        sb.Append("{nodeUid=" + (inode == null ? "null" : Convert.ToString(NativeReflection.Prop(inode, "UId")))
                            + ",nodeType=" + (inode == null ? "null" : inode.GetType().Name)
                            + ",nodeText=" + Convert.ToString(NativeReflection.Prop(inode, "Text"))
                            + ",dbgUid=" + Convert.ToString(NativeReflection.Prop(it, "DebugInfoUId"))
                            + ",refId=" + Convert.ToString(NativeReflection.Prop(it, "RefId"))
                            + ",out=" + Convert.ToString(NativeReflection.Prop(it, "OutputString"))
                            + ",age=" + Convert.ToString(NativeReflection.Prop(it, "DebugValueAge"))
                            + ",valid=" + Convert.ToString(NativeReflection.Prop(it, "IsDebugValueValid"))
                            + ",has=" + Convert.ToString(NativeReflection.Prop(it, "HasDebugValue"))
                            + ",kind=" + (it == null ? "" : it.GetType().Name) + "};");
                    }
                    sb.Append("]");
                }
            }
            catch (Exception ex) { sb.Append(" diagErr=" + ex.GetType().Name); }
            return sb.ToString();
        }
    }
}
