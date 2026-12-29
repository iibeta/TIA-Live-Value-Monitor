// Experimental native-editor reflow prototype.
// At the last stage of native text layout, glyph positions and selection glyph
// positions are widened for virtual value spans. The document, edit buffer,
// clipboard and PLC are untouched. A post-draw pass paints only the reserved
// value boxes. Verified mouse-caret mapping and native selection/highlighting
// are remapped for the same reservations; the prototype has no persistence
// and no write path into the document or PLC.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using HarmonyLib;

namespace TiaStMonitor.EditorPrototype
{
    public static class NativeInlinePrototype
    {
        sealed class Span
        {
            public int EndX, RowY, DrawX, Width, Advance, Uid, RowHeight;
            public int PrefixWidth, PrefixGap;
            public string Value, Kind, Text, Raw;
        }
        sealed class Frame
        {
            public Graphics Graphics;
            public Font Font;
            public int LinePx;
            public ViewState Owner;
            public object View;
            public readonly List<Span> Spans = new List<Span>();
            public readonly List<Rectangle> Selected = new List<Rectangle>();
        }
        sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b) { return object.ReferenceEquals(a, b); }
            public int GetHashCode(object o) { return RuntimeHelpers.GetHashCode(o); }
        }
        sealed class GlyphArt : IDisposable
        {
            public GraphicsPath Path;
            public float Width, Height;
            public RectangleF Ink;
            public void Dispose() { if (Path != null) { Path.Dispose(); Path = null; } }
        }
        // Re-layout and rendering caches belong to one native text view. No
        // font, click map, glyph path or value is shared between open editors.
        sealed class ViewState
        {
            public Font Font;
            public string Family = "", TypographyKey = "";
            public double NativePt;
            public int LinePx, FontPx, WidthVersion;
            public bool Suspended;
            public string SuspendReason = "";
            public int ConsecutiveDrawErrors;
            public List<Span> Spans = new List<Span>();
            public readonly Dictionary<string, int> InkWidths = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly Dictionary<string, GlyphArt> InkArt = new Dictionary<string, GlyphArt>(StringComparer.Ordinal);
            public float ArtDpiY;
            public ulong LastLayoutHash;
            public int LayoutChanges;
            // Live debugger proxies are briefly empty while TIA publishes a
            // scrolled viewport. Keep the last real readout per stable native
            // UId so a repaint never has to discard every other box merely
            // because one native proxy is pending or is a non-inline string.
            public readonly Dictionary<int, string> LastRaw = new Dictionary<int, string>();
            public readonly Dictionary<int, string> LastKind = new Dictionary<int, string>();
        public int BuildTokens, BuildVisible, BuildMonitorable, BuildOffscreen, BuildNonInline, BuildValueFailures, BuildAnchorFailures, BuildUnusableRuns, BuildClipRejected, BuildArrayResolved;
            public int ConsecutiveIncompleteValuePaints;
            public string BuildSample = "", BuildLongSample = "", BuildClip = "", BuildFailureUids = "", BuildFailureDetails = "";
            public Rectangle LastAuthoritativeClip = Rectangle.Empty;
            public void ClearInkArt()
            {
                foreach (GlyphArt a in InkArt.Values) a.Dispose();
                InkArt.Clear(); InkWidths.Clear(); WidthVersion++; ArtDpiY = 0f;
            }
        }
        sealed class FaultState { public long Count; }
        [ThreadStatic] static Frame pending;
        static readonly object Gate = new object();
        static readonly BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        const string PrototypeVersion = "editor-inline-v57-native-array-readout-wired";
        const string ActivePatchId = "tia-st-monitor.editor.inline-prototype.v57";
        static int diagnosticNodeLines;
        static int arrayProbeStarted;
        static int arrayValueResolved;
        // Only the immediately preceding public prototype and this build are
        // needed for an in-process upgrade. Historical releases live in
        // backups, not in the distributable binary.
        static readonly string[] PatchIds = {
            // Keep the retirement list contiguous.  A still-running V35
            // development process was observed in the wild while packaging
            // V46; selective retirement let its older overlay draw alongside
            // this copy.  Retire every editor-inline owner, including the
            // legacy diagnostic id, before installing the current one.
            "tia-st-monitor.editor.inline-prototype.experimental",
            "tia-st-monitor.editor.inline-prototype.v21", "tia-st-monitor.editor.inline-prototype.v22",
            "tia-st-monitor.editor.inline-prototype.v23", "tia-st-monitor.editor.inline-prototype.v24",
            "tia-st-monitor.editor.inline-prototype.v25", "tia-st-monitor.editor.inline-prototype.v26",
            "tia-st-monitor.editor.inline-prototype.v27", "tia-st-monitor.editor.inline-prototype.v28",
            "tia-st-monitor.editor.inline-prototype.v29", "tia-st-monitor.editor.inline-prototype.v30",
            "tia-st-monitor.editor.inline-prototype.v31diag", "tia-st-monitor.editor.inline-prototype.v32",
            "tia-st-monitor.editor.inline-prototype.v33", "tia-st-monitor.editor.inline-prototype.v34",
            "tia-st-monitor.editor.inline-prototype.v35", "tia-st-monitor.editor.inline-prototype.v36",
            "tia-st-monitor.editor.inline-prototype.v37", "tia-st-monitor.editor.inline-prototype.v38",
            "tia-st-monitor.editor.inline-prototype.v39", "tia-st-monitor.editor.inline-prototype.v40",
            "tia-st-monitor.editor.inline-prototype.v41", "tia-st-monitor.editor.inline-prototype.v42",
            "tia-st-monitor.editor.inline-prototype.v43", "tia-st-monitor.editor.inline-prototype.v44",
            "tia-st-monitor.editor.inline-prototype.v45", "tia-st-monitor.editor.inline-prototype.v46",
            "tia-st-monitor.editor.inline-prototype.v47", "tia-st-monitor.editor.inline-prototype.v48",
            "tia-st-monitor.editor.inline-prototype.v49", "tia-st-monitor.editor.inline-prototype.v50",
            "tia-st-monitor.editor.inline-prototype.v51", "tia-st-monitor.editor.inline-prototype.v52",
            "tia-st-monitor.editor.inline-prototype.v53",
            "tia-st-monitor.editor.inline-prototype.v54",
            "tia-st-monitor.editor.inline-prototype.v55",
            "tia-st-monitor.editor.inline-prototype.v56", ActivePatchId
        };
        static string stateDir, logPath;
        static long logBytes;
        static int diagnosticsMode = 1; // 0 off, 1 compact state/layout summary, 2 explicit trace
        const long MaxLogBytes = 512 * 1024;
        const int MinReadableLinePx = 8, MaxReadableLinePx = 48;
        const int MaxInkCacheEntries = 768;
        static Harmony harmony;
        // Prototype switch, drawn and hit-tested inside TIA's own SCL toolbar
        // control. No top-level window, owned window, or floating Form.
        static volatile bool monitorEnabled;
        static volatile bool toggleHot, togglePressed;
        static Control sclToolbar;
        static IEnumerable nativeItemsSource;
        static Rectangle toggleBounds = Rectangle.Empty;
        static int nativeRightEdge;
        static ToolTip nativeTip;
        static readonly Dictionary<object, ViewState> views = new Dictionary<object, ViewState>(new ReferenceComparer());
        static readonly Dictionary<string, FaultState> faults = new Dictionary<string, FaultState>(StringComparer.Ordinal);
        static readonly Dictionary<int, HashSet<string>> observedValues = new Dictionary<int, HashSet<string>>();
        static long prefixCalls, postfixCalls, valuesRead, layoutChanges, typographyChanges, glyphsDrawn, glyphsClipped, geometrySkips, errorCount, widthHits, widthMisses, artHits, artMisses, blockedPaintCalls, glyphlessPaintCalls, clippedAuxiliaryPaints, incompleteValuePaints, suppressedIncompletePaints;
        static bool geometryDumped;

        static void AppendLog(string s)
        {
            lock (Gate)
            {
                try
                {
                    if (logBytes > MaxLogBytes)
                    {
                        string old = logPath + ".1";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(logPath, old); logBytes = 0;
                    }
                    string line = DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + "\r\n";
                    int bytes = Encoding.UTF8.GetByteCount(line);
                    File.AppendAllText(logPath, line, new UTF8Encoding(false));
                    logBytes += bytes;
                }
                catch { }
            }
        }
        // Compact mode records state transitions and numeric fingerprints, not
        // every repaint or every variable occurrence. Full trace is explicit
        // opt-in for a short diagnostic session.
        static void Log(string s) { if (diagnosticsMode >= 1) AppendLog(s); }
        static void Trace(string s) { if (diagnosticsMode >= 2) AppendLog(s); }
        static void Important(string s) { AppendLog(s); }
        static void OpenLog(string dir)
        {
            stateDir = Path.GetFullPath(dir);
            Directory.CreateDirectory(stateDir);
            logPath = Path.Combine(stateDir, "editor-proto.log");
            diagnosticsMode = 1;
            try
            {
                string setting = Path.Combine(stateDir, "diagnostics.txt");
                if (File.Exists(setting))
                {
                    string mode = File.ReadAllText(setting).Trim().ToLowerInvariant();
                    if (mode == "off") diagnosticsMode = 0;
                    else if (mode == "full" || mode == "trace") diagnosticsMode = 2;
                }
            }
            catch { diagnosticsMode = 1; }
            logBytes = File.Exists(logPath) ? new FileInfo(logPath).Length : 0;
        }
        static void ReportFault(string area, Exception ex)
        {
            Interlocked.Increment(ref errorCount);
            string key = area + ":" + ex.GetType().Name;
            long count = 0;
            lock (Gate)
            {
                FaultState f;
                if (!faults.TryGetValue(key, out f)) { f = new FaultState(); faults[key] = f; }
                count = ++f.Count;
                // First occurrences carry a stack for diagnosis. Repeats are
                // counted, never written on every native repaint.
                if (count <= 2 || count % 100 == 0)
                    AppendLog("FAULT count=" + count + " area=" + area + " " + ex.GetType().Name + ": " + ex.Message
                        + (count == 1 ? "\r\n" + ex.StackTrace : ""));
            }
        }
        static void Error(Exception ex) { ReportFault("native", ex); }
        static string ViewId(object view)
        {
            Control c = view as Control;
            return c == null ? RuntimeHelpers.GetHashCode(view).ToString("X8") : c.Handle.ToString("X");
        }
        // One-shot, read-only description of the native view geometry. The
        // useful distinction is full viewport paint versus a dirty-region
        // auxiliary paint; GDI+ ClipBounds alone cannot reveal that on the
        // first frame. Never writes a native field or property.
        static void DumpViewGeometry(object view, Rectangle clip, int tokenCount)
        {
            if (geometryDumped || diagnosticsMode < 2) return;
            geometryDumped = true;
            try
            {
                Type t = view.GetType();
                StringComparer ci = StringComparer.OrdinalIgnoreCase;
                StringBuilder sb = new StringBuilder("VIEW_GEOMETRY type=" + t.AssemblyQualifiedName + " clip=" + clip + " tokens=" + tokenCount);
                for (Type k = t; k != null && k != typeof(object); k = k.BaseType)
                {
                    foreach (FieldInfo f in k.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (!f.Name.IndexOf("width", StringComparison.OrdinalIgnoreCase).Equals(-1) && false) continue;
                        string n = f.Name;
                        if (n.IndexOf("client", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("bound", StringComparison.OrdinalIgnoreCase) < 0
                            && n.IndexOf("rect", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("size", StringComparison.OrdinalIgnoreCase) < 0
                            && n.IndexOf("scroll", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("offset", StringComparison.OrdinalIgnoreCase) < 0
                            && n.IndexOf("width", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("height", StringComparison.OrdinalIgnoreCase) < 0
                            && n.IndexOf("zoom", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("viewport", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        if (f.IsStatic) continue;
                        string v; try { object o = f.GetValue(view); v = o == null ? "<null>" : Convert.ToString(o, CultureInfo.InvariantCulture); } catch (Exception ex) { v = "<" + ex.GetType().Name + ">"; }
                        sb.Append(" F:").Append(k.Name).Append(".").Append(n).Append("=").Append(v);
                    }
                    foreach (PropertyInfo p in k.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (p.GetIndexParameters().Length != 0 || !p.CanRead) continue;
                        string n = p.Name;
                        if (n.IndexOf("client", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("bound", StringComparison.OrdinalIgnoreCase) < 0
                            && n.IndexOf("rect", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("size", StringComparison.OrdinalIgnoreCase) < 0
                            && n.IndexOf("scroll", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("offset", StringComparison.OrdinalIgnoreCase) < 0
                            && n.IndexOf("width", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("height", StringComparison.OrdinalIgnoreCase) < 0
                            && n.IndexOf("zoom", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("viewport", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        string v; try { object o = p.GetValue(view, null); v = o == null ? "<null>" : Convert.ToString(o, CultureInfo.InvariantCulture); } catch (Exception ex) { v = "<" + ex.GetType().Name + ">"; }
                        sb.Append(" P:").Append(k.Name).Append(".").Append(n).Append("=").Append(v);
                    }
                }
                Control c = view as Control;
                if (c != null) sb.Append(" Control.Bounds=").Append(c.Bounds).Append(" Client=").Append(c.ClientRectangle)
                    .Append(" Size=").Append(c.Size).Append(" Parent=").Append(c.Parent == null ? "<null>" : c.Parent.GetType().FullName);
                Trace(sb.ToString());
            }
            catch (Exception ex) { Trace("VIEW_GEOMETRY_ERROR " + ex.GetType().Name + ": " + ex.Message); }
        }
        static void DumpHealth(string reason)
        {
            Important("HEALTH reason=" + reason + " mode=" + diagnosticsMode + " prefixCalls=" + Interlocked.Read(ref prefixCalls)
                + " paintCalls=" + Interlocked.Read(ref postfixCalls) + " valuesRead=" + Interlocked.Read(ref valuesRead)
                + " typographyChanges=" + Interlocked.Read(ref typographyChanges) + " layoutChanges=" + Interlocked.Read(ref layoutChanges)
                + " glyphsDrawn=" + Interlocked.Read(ref glyphsDrawn) + " glyphsClipped=" + Interlocked.Read(ref glyphsClipped)
                + " geometrySkips=" + Interlocked.Read(ref geometrySkips) + " blockedPaints=" + Interlocked.Read(ref blockedPaintCalls)
                + " glyphlessPaints=" + Interlocked.Read(ref glyphlessPaintCalls)
                + " clippedAuxiliaryPaints=" + Interlocked.Read(ref clippedAuxiliaryPaints)
                + " incompleteValuePaints=" + Interlocked.Read(ref incompleteValuePaints)
                + " suppressedIncompletePaints=" + Interlocked.Read(ref suppressedIncompletePaints)
                + " widthHits=" + Interlocked.Read(ref widthHits) + " widthMisses=" + Interlocked.Read(ref widthMisses)
                + " artHits=" + Interlocked.Read(ref artHits) + " artMisses=" + Interlocked.Read(ref artMisses)
                + " errors=" + Interlocked.Read(ref errorCount) + " logBytes=" + logBytes);
        }
        static object Field(object o, string name)
        {
            if (o == null) return null;
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, All);
                if (f != null) return f.GetValue(o);
            }
            return null;
        }
        static object Prop(object o, string name)
        {
            if (o == null) return null;
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                PropertyInfo p = t.GetProperty(name, All);
                if (p != null && p.GetIndexParameters().Length == 0) return p.GetValue(o, null);
            }
            return null;
        }

        static bool NativeValue(object dm, out string value, out string kind, int uid)
        {
            value = null; kind = "";
            object container = Field(dm, "m_DebugValueContainer");
            IDictionary outer = Field(container, "m_DebugValues") as IDictionary;
            if (outer == null || !outer.Contains(uid)) return false;
            IDictionary inner = outer[uid] as IDictionary;
            if (inner == null) return false;
            foreach (object proxy in inner.Values)
            {
                if (proxy == null) continue;
                object valid = Prop(proxy, "StatusValid");
                if (!(valid is bool) || !(bool)valid) continue;
                string s = Prop(proxy, "OutputString") as string;
                if (s == null) continue;
                object ageObj = Prop(proxy, "Age");
                if (ageObj != null)
                {
                    int age;
                    try { age = Convert.ToInt32(ageObj); } catch { continue; }
                    if (age < 0 || age > 1) continue;
                }
                object dt = Prop(proxy, "DataType");
                kind = dt == null ? "" : dt.ToString();
                value = s;
                return true;
            }
            return false;
        }

        // TIA publishes scalar occurrences under their own SCLSymVar UId.
        // For an indexed array occurrence it instead publishes the element's
        // value under the enclosing SCLExpression UId (the array symbol's
        // grandparent: SCLSymVar -> index SCLExpression -> value SCLExpression).
        // Reading that native proxy is still a read-only observation of the
        // live debugger; it never evaluates or guesses a missing element.
        static bool NativeArrayElementValue(object dm, object node, out string value, out string kind)
        {
            value = null; kind = "";
            string tip = Convert.ToString(Prop(node, "ToolTipText"));
            string symbol = Convert.ToString(Prop(node, "Symbol"));
            if ((tip == null || !tip.StartsWith("Array[", StringComparison.OrdinalIgnoreCase))
                && (symbol == null || symbol.IndexOf("Type=Array[", StringComparison.OrdinalIgnoreCase) < 0))
                return false;
            object indexExpression = Prop(node, "Parent");
            object valueExpression = indexExpression == null ? null : Prop(indexExpression, "Parent");
            object ownerUid = valueExpression == null ? null : Prop(valueExpression, "UId");
            if (ownerUid == null) return false;
            return NativeValue(dm, out value, out kind, Convert.ToInt32(ownerUid));
        }

        // Read-only diagnostic for the atomic-layout gate: an absent or
        // temporarily invalid proxy must be distinguishable from a symbol
        // whose native value was simply not published in this viewport yet.
        static string NativeFailureReason(object dm, int uid)
        {
            try
            {
                object container = Field(dm, "m_DebugValueContainer");
                if (container == null) return "container=null";
                IDictionary outer = Field(container, "m_DebugValues") as IDictionary;
                if (outer == null) return "outer=null";
                if (!outer.Contains(uid)) return "outer=missing";
                object slot = outer[uid];
                IDictionary inner = slot as IDictionary;
                if (inner == null) return "inner=null slotType=" + (slot == null ? "null" : slot.GetType().FullName);
                if (inner.Count == 0) return "inner=empty";
                StringBuilder detail = new StringBuilder();
                int count = 0;
                foreach (object proxy in inner.Values)
                {
                    if (count++ >= 4) break;
                    if (detail.Length > 0) detail.Append(";");
                    if (proxy == null) { detail.Append("proxy=null"); continue; }
                    object valid = Prop(proxy, "StatusValid");
                    object age = Prop(proxy, "Age");
                    object dt = Prop(proxy, "DataType");
                    object output = Prop(proxy, "OutputString");
                    detail.Append("proxy=").Append(proxy.GetType().FullName)
                        .Append(" valid=").Append(valid == null ? "<null>" : Convert.ToString(valid))
                        .Append(" age=").Append(age == null ? "<null>" : Convert.ToString(age))
                        .Append(" kind=").Append(dt == null ? "<null>" : Convert.ToString(dt))
                        .Append(" output=").Append(output == null ? "<null>" : Convert.ToString(output));
                }
                return detail.ToString();
            }
            catch (Exception ex) { return "probe-error=" + ex.GetType().Name + ": " + ex.Message; }
        }

        // Temporary, read-only field probe for the one operator-reported
        // case where the native monitor shows an array element but the
        // syntax symbol's UId is not directly present in m_DebugValues.
        // It only reads frames and writes diagnostic text to our own log.
        static string BriefMember(object value)
        {
            if (value == null) return "<null>";
            string s;
            try { s = Convert.ToString(value, CultureInfo.InvariantCulture); }
            catch { s = "<" + value.GetType().Name + ">"; }
            if (s == null) s = "<null>";
            if (s.Length > 180) s = s.Substring(0, 180) + "…";
            return s.Replace("\r", "\\r").Replace("\n", "\\n");
        }

        static string ObjectMembers(object o)
        {
            if (o == null) return "<null>";
            StringBuilder m = new StringBuilder();
            for (Type t = o.GetType(); t != null && t != typeof(object); t = t.BaseType)
            {
                foreach (FieldInfo f in t.GetFields(All))
                {
                    if (f.IsStatic) continue;
                    if (m.Length > 0) m.Append("; ");
                    m.Append("F:").Append(f.Name).Append("=");
                    try { m.Append(BriefMember(f.GetValue(o))); } catch (Exception ex) { m.Append("<" + ex.GetType().Name + ">"); }
                }
                foreach (PropertyInfo p in t.GetProperties(All))
                {
                    if (p.GetIndexParameters().Length != 0 || !p.CanRead) continue;
                    if (m.Length > 0) m.Append("; ");
                    m.Append("P:").Append(p.Name).Append("=");
                    try { m.Append(BriefMember(p.GetValue(o, null))); } catch (Exception ex) { m.Append("<" + ex.GetType().Name + ">"); }
                }
            }
            return m.ToString();
        }

        static void ArrayFieldProbe(object dm, object node, object tree)
        {
            if (diagnosticsMode < 2 || Interlocked.Increment(ref arrayProbeStarted) > 1200) return;
            try
            {
                object container = Field(dm, "m_DebugValueContainer");
                IDictionary outer = Field(container, "m_DebugValues") as IDictionary;
                if (outer == null) return;
                int uid = Convert.ToInt32(Prop(node, "UId"));
                object up = node;
                for (int hop = 0; up != null && hop < 5; hop++)
                {
                    Trace("ARRAY_PARENT child=" + uid + " hop=" + hop + " type=" + up.GetType().FullName
                        + " uid=" + BriefMember(Prop(up, "UId")) + " text=" + BriefMember(Prop(up, "Text"))
                        + " class=" + BriefMember(Prop(up, "ClassType")) + " index=" + BriefMember(Prop(up, "Index"))
                        + " symbolId=" + BriefMember(Prop(up, "SymbolId")) + " hasData=" + BriefMember(Prop(up, "HasData"))
                        + " hasDebug=" + BriefMember(Prop(up, "HasDebugValue")) + " monitorable=" + BriefMember(Prop(up, "IsMonitorable"))
                        + " parentTypes=" + BriefMember(Prop(up, "ClassType")));
                    up = Prop(up, "Parent");
                }
                for (int d = -16; d <= 48; d++)
                {
                    string v, k;
                    if (NativeValue(dm, out v, out k, uid + d))
                        Trace("ARRAY_NEAR uid=" + uid + " key=" + (uid + d) + " delta=" + d + " kind=" + k + " output=" + BriefMember(v));
                }
                Trace("ARRAY_NEAR_END uid=" + uid + " outerCount=" + outer.Count);
            }
            catch (Exception ex) { Trace("ARRAY_PROBE_ERROR " + ex.GetType().Name + ": " + ex.Message); }
        }

        // Native debugger nodes expose both presentation strings (for example
        // TRUE or T#0MS) and raw storage forms (16#0001 or a raw byte array),
        // depending on the operand. Present one consistent, human-readable
        // value in both places. This is display formatting only: the original
        // debugger string is retained in the diagnostic log, never fed back to
        // the PLC or document.
        static string DisplayValue(string kind, string raw)
        {
            string k = KindKey(kind);
            string t = (raw ?? "").Trim();
            string hex = null;
            if (t.StartsWith("16#", StringComparison.OrdinalIgnoreCase))
                hex = t.Substring(3).Replace("_", "");
            switch (k)
            {
                case "bool":
                    if (hex != null) return Convert.ToUInt64(hex, 16) == 0 ? "FALSE" : "TRUE";
                    return string.Equals(t, "TRUE", StringComparison.OrdinalIgnoreCase) ? "TRUE" : "FALSE";
                case "sint": return hex == null ? t : SignedHex(hex, 8).ToString(CultureInfo.InvariantCulture);
                case "int": return hex == null ? t : SignedHex(hex, 16).ToString(CultureInfo.InvariantCulture);
                case "dint": return hex == null ? t : SignedHex(hex, 32).ToString(CultureInfo.InvariantCulture);
                case "lint": return hex == null ? t : SignedHex(hex, 64).ToString(CultureInfo.InvariantCulture);
                case "usint": case "uint": case "udint":
                    return hex == null ? t : Convert.ToUInt64(hex, 16).ToString(CultureInfo.InvariantCulture);
                case "ulint":
                    return hex == null ? t : Convert.ToUInt64(hex, 16).ToString(CultureInfo.InvariantCulture);
                // S7 bit-string types conventionally stay hexadecimal; the
                // signed/unsigned numeric families above stay decimal.
                case "byte": return hex == null ? t : BitStringHex(hex, 2, 2);
                case "word": return hex == null ? t : BitStringHex(hex, 4, 4);
                case "dword": return hex == null ? t : BitStringHex(hex, 8, 4);
                case "lword": return hex == null ? t : BitStringHex(hex, 16, 4);
                case "real":
                    if (hex == null) return t;
                    return FloatText(BitConverter.ToSingle(BitConverter.GetBytes(Convert.ToUInt32(hex, 16)), 0), "G7");
                case "lreal":
                    if (hex == null) return t;
                    return FloatText(BitConverter.ToDouble(BitConverter.GetBytes(Convert.ToUInt64(hex, 16)), 0), "G10");
                case "time":
                    if (hex != null) return TimeText(Convert.ToUInt32(hex, 16));
                    return t.StartsWith("T#", StringComparison.OrdinalIgnoreCase) ? "T#" + t.Substring(2).ToLowerInvariant() : t;
                case "date":
                    if (hex == null) return t;
                    try
                    {
                        DateTime d = new DateTime(1990, 1, 1).AddDays(Convert.ToInt32(hex, 16));
                        return "D#" + d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    }
                    catch { return t; }
                case "char":
                    if (hex != null) return "CHAR#'" + EscapeValueChar((char)Convert.ToUInt32(hex, 16)) + "'";
                    if (t.StartsWith("'") && t.EndsWith("'") && t.Length >= 2) return "CHAR#" + t;
                    return t;
                case "wchar":
                    if (hex != null) return "WCHAR#'" + EscapeValueChar((char)Convert.ToUInt32(hex, 16)) + "'";
                    if (t.StartsWith("WCHAR#", StringComparison.OrdinalIgnoreCase)) return t;
                    if (t.StartsWith("'") && t.EndsWith("'") && t.Length >= 2) return "WCHAR#" + t;
                    return t;
                case "dtl":
                    if (t.StartsWith("X#", StringComparison.OrdinalIgnoreCase)) return DtlText(t);
                    if (t.StartsWith("DTL#", StringComparison.OrdinalIgnoreCase) && t.Length > 15)
                    {
                        string iso = t.Substring(4);
                        try { iso = iso.Substring(0, 10) + " " + iso.Substring(11); } catch { }
                        return iso;
                    }
                    return t;
                case "string":
                    return hex == null && !t.StartsWith("X#", StringComparison.OrdinalIgnoreCase) ? t : StringText(t);
                case "wstring":
                    return hex == null && !t.StartsWith("X#", StringComparison.OrdinalIgnoreCase) ? t : WStringText(t);
                default:
                    return t;
            }
        }

        static long SignedHex(string hex, int bits)
        {
            ulong u = Convert.ToUInt64(hex, 16);
            if (bits == 64) return unchecked((long)u);
            ulong sign = 1UL << (bits - 1);
            u &= (sign << 1) - 1;
            return unchecked((long)((u & sign) != 0 ? u - (sign << 1) : u));
        }

        static string BitStringHex(string hex, int digits, int group)
        {
            string s = Convert.ToUInt64(hex, 16).ToString("X" + digits, CultureInfo.InvariantCulture).PadLeft(digits, '0');
            StringBuilder b = new StringBuilder("16#");
            for (int i = 0; i < s.Length; i++)
            {
                if (i > 0 && (s.Length - i) % group == 0) b.Append('_');
                b.Append(s[i]);
            }
            return b.ToString();
        }

        static string FloatText(double v, string format)
        {
            string s = v.ToString(format, CultureInfo.InvariantCulture);
            if (s.IndexOf('.') < 0 && s.IndexOf('E') < 0 && s.IndexOf("NaN", StringComparison.OrdinalIgnoreCase) < 0
                && s.IndexOf("Infinity", StringComparison.OrdinalIgnoreCase) < 0) s += ".0";
            return s;
        }

        static string TimeText(uint totalMs)
        {
            uint days = totalMs / 86400000u;
            uint ms = totalMs % 86400000u;
            uint hours = ms / 3600000u;
            ms %= 3600000u;
            uint minutes = ms / 60000u;
            ms %= 60000u;
            uint seconds = ms / 1000u;
            ms %= 1000u;
            StringBuilder b = new StringBuilder("T#");
            if (days > 0) b.Append(days.ToString(CultureInfo.InvariantCulture)).Append('d');
            if (hours > 0 || days > 0) b.Append(hours.ToString(CultureInfo.InvariantCulture)).Append('h');
            if (minutes > 0 || hours > 0 || days > 0) b.Append(minutes.ToString(CultureInfo.InvariantCulture)).Append('m');
            if (seconds > 0 || minutes > 0 || hours > 0 || days > 0) b.Append(seconds.ToString(CultureInfo.InvariantCulture)).Append('s');
            b.Append(ms.ToString(CultureInfo.InvariantCulture)).Append("ms");
            return b.ToString();
        }

        static byte[] RawBytes(string raw)
        {
            string t = (raw ?? "").Trim();
            if (!t.StartsWith("X#(", StringComparison.OrdinalIgnoreCase) || !t.EndsWith(")")) return null;
            string[] parts = t.Substring(3, t.Length - 4).Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            byte[] bytes = new byte[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!byte.TryParse(parts[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[i])) return null;
            return bytes;
        }

        static string EscapeValueChar(char c)
        {
            if (c == '\'') return "\\'";
            if (c == '\r') return "\\r";
            if (c == '\n') return "\\n";
            if (c == '\t') return "\\t";
            if (char.IsControl(c)) return "\\x" + ((int)c).ToString("X2", CultureInfo.InvariantCulture);
            return c.ToString();
        }

        static string StringText(string raw)
        {
            byte[] b = RawBytes(raw);
            if (b == null || b.Length < 2 || b[1] > b[0] || 2 + b[1] > b.Length) return raw;
            StringBuilder s = new StringBuilder();
            for (int i = 0; i < b[1]; i++) s.Append(EscapeValueChar((char)b[2 + i]));
            return "'" + s + "'";
        }

        static string WStringText(string raw)
        {
            byte[] b = RawBytes(raw);
            if (b == null || b.Length < 4) return raw;
            int max = (b[0] << 8) | b[1], count = (b[2] << 8) | b[3];
            if (count > max || 4 + 2 * count > b.Length) return raw;
            StringBuilder s = new StringBuilder();
            for (int i = 0; i < count; i++) s.Append(EscapeValueChar((char)((b[4 + 2 * i] << 8) | b[5 + 2 * i])));
            return "WSTRING#'" + s + "'";
        }

        static string DtlText(string raw)
        {
            byte[] b = RawBytes(raw);
            if (b == null || b.Length < 12) return raw;
            int year = b[0] | (b[1] << 8);
            int month = b[2], day = b[3];
            int hour = (b[5] >> 4) * 10 + (b[5] & 15);
            int minute = (b[6] >> 4) * 10 + (b[6] & 15);
            int second = (b[7] >> 4) * 10 + (b[7] & 15);
            if (year < 1970 || year > 2200 || month < 1 || month > 12 || day < 1 || day > 31
                || hour > 23 || minute > 59 || second > 59) return raw;
            return string.Format(CultureInfo.InvariantCulture, "{0:0000}-{1:00}-{2:00} {3:00}:{4:00}:{5:00}", year, month, day, hour, minute, second);
        }

        static Type editorType, changeType;
        static MethodInfo getRC, rcToPx;
        static ConstructorInfo[] nodeCtors;
        // TIA rebuilds ScaledFont and line metrics at each zoom. The derived
        // face and all its measurements are cached on this view only, and are
        // discarded on change. There is deliberately no fallback face: if the
        // native metrics cannot be trusted, the prototype paints nothing.
        static void SuspendTypography(ViewState st, object view, string reason)
        {
            bool changed = !st.Suspended || st.SuspendReason != reason;
            st.Suspended = true; st.SuspendReason = reason;
            st.Spans = new List<Span>();
            st.ClearInkArt();
            if (st.Font != null) { try { st.Font.Dispose(); } catch { } st.Font = null; }
            st.Family = ""; st.TypographyKey = ""; st.NativePt = 0; st.LinePx = 0; st.FontPx = 0;
            if (changed) Log("TYPOGRAPHY_BLOCKED view=" + ViewId(view) + " reason=" + reason + " overlayPainted=false");
        }

        static bool SyncNativeTypography(object view, ViewState st)
        {
            Font native = null;
            try { native = Prop(view, "ScaledFont") as Font; } catch { }
            if (native == null) { SuspendTypography(st, view, "native-font-unavailable"); return false; }
            double pt; int newLine;
            try
            {
                pt = native.SizeInPoints;
                object rawLine = Prop(view, "LineHeightTotalPX");
                if (rawLine == null) { SuspendTypography(st, view, "native-line-height-unavailable"); return false; }
                newLine = Convert.ToInt32(rawLine);
            }
            catch { SuspendTypography(st, view, "native-metrics-unreadable"); return false; }
            if (double.IsNaN(pt) || double.IsInfinity(pt) || pt < 0.1 || pt > 72)
            { SuspendTypography(st, view, "font-size-out-of-limits"); return false; }
            if (newLine < MinReadableLinePx || newLine > MaxReadableLinePx)
            {
                SuspendTypography(st, view, "line-px=" + newLine + "-outside-" + MinReadableLinePx + ".." + MaxReadableLinePx);
                return false;
            }
            string family, key;
            object scale, chars;
            try
            {
                family = native.FontFamily.Name; scale = Prop(view, "ScaleFactor"); chars = Prop(view, "CharSizePX");
                key = string.Format(CultureInfo.InvariantCulture, "{0}|{1:0.###}|{2}|{3}|{4}", family, pt, newLine, scale ?? "?", chars ?? "?");
            }
            catch { SuspendTypography(st, view, "native-metrics-format-error"); return false; }
            if (st.Font == null || st.Suspended || st.TypographyKey != key)
            {
                Font next;
                try { next = new Font(native.FontFamily, (float)pt, FontStyle.Bold, GraphicsUnit.Point); }
                catch { SuspendTypography(st, view, "overlay-face-unavailable"); return false; }
                if (next.SizeInPoints < 0.1f) { next.Dispose(); SuspendTypography(st, view, "overlay-face-invalid"); return false; }
                Font old = st.Font;
                st.ClearInkArt(); st.Font = next; st.Family = family; st.NativePt = pt; st.LinePx = newLine;
                st.FontPx = Math.Max(1, (int)Math.Round(next.SizeInPoints * 96f / 72f));
                st.TypographyKey = key; st.Suspended = false; st.SuspendReason = ""; st.ConsecutiveDrawErrors = 0;
                if (old != null) { try { old.Dispose(); } catch { } }
                Interlocked.Increment(ref typographyChanges);
                Log(string.Format(CultureInfo.InvariantCulture,
                    "NATIVE_TYPOGRAPHY view={0} zoom={1} family={2} nativePt={3:0.###} overlayPt={4:0.###} linePx={5} fontPx={6} charPX={7} state=active",
                    ViewId(view), scale ?? "?", family, pt, next.SizeInPoints, newLine, st.FontPx, chars ?? "?"));
            }
            st.Suspended = false; st.SuspendReason = "";
            return true;
        }

        static void ResolveNative(object overlay, out object view, out object tree, out object handler, out object dm)
        {
            view = Field(overlay, "m_TextViewCtrl");
            if (view == null) view = Field(overlay, "m_TextView");
            object logic = Prop(view, "ViewLogic");
            tree = Prop(logic, "PLTree");
            handler = Prop(view, "CaretHandler");
            dm = Field(view, "m_DebugManager");
            if (editorType == null)
            {
                Assembly asm = tree.GetType().Assembly;
                changeType = asm.GetType("Siemens.Automation.CommonServices.TextEditor.ChangeNode", true);
                nodeCtors = changeType.GetConstructors();
                foreach (MethodInfo m in tree.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance))
                    if (m.Name == "GetPositionRCFromRangeNode") { getRC = m; break; }
                foreach (MethodInfo m in handler.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance))
                    if (m.Name == "VirtualRCToPX") { rcToPx = m; break; }
                editorType = tree.GetType();
            }
            // Typography is synchronized at paint entry in the caller's view
            // state; caret/selection helpers never mutate face caches.
        }

        static Point Edge(object node, int offset, string edge, object tree, object handler)
        {
            Type nt = node.GetType();
            ConstructorInfo ctor = null;
            foreach (ConstructorInfo c in nodeCtors)
            {
                ParameterInfo[] p = c.GetParameters();
                if (p.Length == 4 && p[0].ParameterType.IsAssignableFrom(nt)) { ctor = c; break; }
            }
            if (ctor == null) throw new MissingMethodException("ChangeNode for " + nt.FullName);
            ParameterInfo[] cp = ctor.GetParameters();
            object cn = ctor.Invoke(new object[] { node, offset, Enum.Parse(cp[2].ParameterType, edge), Enum.Parse(cp[3].ParameterType, "Visible") });
            object rc = getRC.Invoke(tree, new object[] { cn, true, null });
            return (Point)rcToPx.Invoke(handler, new object[] { (Point)rc });
        }

        static int TextWidth(Graphics g, string s, Font face)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            using (StringFormat f = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoClip | StringFormatFlags.NoWrap })
                return (int)Math.Ceiling(g.MeasureString(s, face, 4000, f).Width);
        }
        static int MeasureInk(Graphics g, ViewState st, string s)
        {
            int width;
            lock (st.InkWidths)
            {
                if (st.InkWidths.TryGetValue(s, out width)) { Interlocked.Increment(ref widthHits); return width; }
            }
            int measured = TextWidth(g, s, st.Font);
            lock (st.InkWidths)
            {
                if (st.InkWidths.Count < 1024) st.InkWidths[s] = measured;
            }
            Interlocked.Increment(ref widthMisses);
            return measured;
        }

        static string KindKey(string kind)
        {
            return (kind ?? "").Trim().Replace("_", "").Replace(" ", "").ToLowerInvariant();
        }

        static bool IsBoolKind(string kind)
        {
            string k = KindKey(kind);
            return k == "bool" || k == "boolean";
        }

        // Fixed-width reserves by declared PLC type. Widths never depend on a
        // particular occurrence or on the current value of a numeric type.
        // Strings retain at least their current full native rendering.
        static string WidthReference(string kind, string actual)
        {
            switch (KindKey(kind))
            {
                case "bool": case "boolean": return "FALSE";
                case "sint": return "-128";
                case "int": return "-32768";
                case "dint": return "-2147483648";
                case "lint": return "-9223372036854775808";
                case "usint": return "255";
                case "uint": return "65535";
                case "udint": return "4294967295";
                case "ulint": return "18446744073709551615";
                case "byte": return "16#FF";
                case "word": return "16#FFFF";
                case "dword": return "16#FFFF_FFFF";
                case "lword": return "16#FFFF_FFFF_FFFF_FFFF";
        // Worst printable escaped form; ordinary characters share
                // this stable slot instead of resizing the frame.
                case "char": return "CHAR#'\\x7F'";
                case "wchar": return "WCHAR#'\\x7F'";
                case "real": return "-3.402823E+38";
                case "lreal": return "-1.797693135E+308";
                // DisplayValue() renders normalized TIME text in lowercase.
                // This is a floor rather than a fixed full-range width: short
                // readings such as T#0ms still get a comfortable box, while a
                // longer current reading expands the slot via its measured ink.
                // Full default forms, including fields omitted for small
                // durations. Never size these slots from the latest sample.
                case "time": return "T#-24d20h31m23s648ms";
                case "ltime": return "LT#-10675199d02h48m05s477ms580us";
                case "s5time": return "S5T#2H46M30S";
                case "date": return "D#2169-06-06";
                case "tod": case "timeofday": return "TOD#23:59:59.999";
                case "dt": case "datetime": case "dateandtime": return "DT#2080-12-31-23:59:59.999";
                case "dtl": return "2080-12-31 23:59:59.999";
                case "string": return "''";
                case "wstring": return "WSTRING#''";
                default: return actual ?? "";
            }
        }

        // Intrinsically textual values follow their content. Numeric and BOOL
        // readouts use a type-level slot so a live refresh cannot make those
        // boxes expand and contract every cycle. TIME is deliberately absent:
        // its type reference is an adaptive minimum, and the measured current
        // value may expand beyond that floor when the duration gets longer.
        static bool UsesContentWidth(string kind)
        {
            // Every inline scalar uses the width of its declared display
            // template. Dates, durations and LREAL must not make following
            // source text move as their current digits change.
            return false;
        }

        static bool IsStringKind(string kind)
        {
            string k = KindKey(kind);
            return k == "string" || k == "wstring";
        }

        static bool IsGlyphToken(object token)
        {
            string t = Prop(token, "StringToDraw") as string;
            return t != null && t.Length > 0;
        }

        static List<object> Flatten(IEnumerable buffers)
        {
            List<object> result = new List<object>();
            if (buffers == null) return result;
            foreach (object styleList in buffers)
            {
                IEnumerable list = styleList as IEnumerable;
                if (list == null) continue;
                foreach (object token in list) if (IsGlyphToken(token)) result.Add(token);
            }
            result.Sort(delegate(object a, object b)
            {
                Point pa = (Point)Prop(a, "DrawLocationPX"), pb = (Point)Prop(b, "DrawLocationPX");
                int c = pa.Y.CompareTo(pb.Y);
                if (c != 0) return c;
                c = pa.X.CompareTo(pb.X);
                if (c != 0) return c;
                return string.CompareOrdinal(Prop(a, "StringToDraw") as string, Prop(b, "StringToDraw") as string);
            });
            return result;
        }

        static bool SameTokenText(string nodeText, string glyph)
        {
            if (nodeText == null || glyph == null) return false;
            if (nodeText == glyph) return true;
            // The syntax renderer includes quotes on identifiers which need
            // them (for example "int"). Some native symbol nodes expose the
            // unquoted spelling. Never match a keyword or a partial token.
            string a = nodeText.Trim('"'), b = glyph.Trim('"');
            if (a != b) return false;
            return nodeText.Length == glyph.Length || nodeText.Trim('"').Length == nodeText.Length || glyph.Trim('"').Length == glyph.Length;
        }

        // A native highlighted fragment splits one identifier into several
        // PosString runs (for example [105:"in] [126:t"]). Match the logical
        // source name across adjacent runs on the same row and return all the
        // original glyph pieces which belong to this variable occurrence.
        static bool TryMatchRun(List<object> tokens, string source, List<object> used, int rowY, out List<object> run)
        {
            run = new List<object>();
            if (source == null) return false;
            for (int start = 0; start < tokens.Count; start++)
            {
                Point sp = (Point)Prop(tokens[start], "DrawLocationPX");
                if (Math.Abs(sp.Y - rowY) > 1 || ContainsRef(used, tokens[start])) continue;
                StringBuilder joined = new StringBuilder();
                List<object> candidateRun = new List<object>();
                for (int i = start; i < tokens.Count; i++)
                {
                    Point p = (Point)Prop(tokens[i], "DrawLocationPX");
                    if (Math.Abs(p.Y - rowY) > 1 || ContainsRef(used, tokens[i])) break;
                    if (candidateRun.Count > 0)
                    {
                        Point prev = (Point)Prop(candidateRun[candidateRun.Count - 1], "DrawLocationPX");
                        if (p.X <= prev.X) break;
                    }
                    string part = Prop(tokens[i], "StringToDraw") as string;
                    if (string.IsNullOrEmpty(part)) break;
                    candidateRun.Add(tokens[i]);
                    joined.Append(part);
                    if (SameTokenText(source, joined.ToString()))
                    {
                        run.AddRange(candidateRun);
                        return true;
                    }
                    if (joined.Length > source.Length + 2) break;
                }
            }
            return false;
        }

        static List<Span> BuildSpans(object overlay, Graphics g, object view, object tree, object handler, object dm, IEnumerable glyphs, ViewState st)
        {
            List<Span> result = new List<Span>();
        st.BuildTokens = 0; st.BuildVisible = 0; st.BuildMonitorable = 0; st.BuildOffscreen = 0; st.BuildNonInline = 0; st.BuildValueFailures = 0; st.BuildArrayResolved = 0;
            st.BuildAnchorFailures = 0; st.BuildUnusableRuns = 0; st.BuildClipRejected = 0; st.BuildSample = ""; st.BuildLongSample = ""; st.BuildClip = g.ClipBounds + "/" + g.VisibleClipBounds; st.BuildFailureUids = ""; st.BuildFailureDetails = "";
            if (dm == null || tree == null || handler == null) return result;
            List<object> tokens = Flatten(glyphs);
            st.BuildTokens = tokens.Count;
            List<object> used = new List<object>();
            object root = Prop(tree, "Root");
            if (root == null) return result;
            List<object> visible = new List<object>();
            object cur = root;
            int guard = 0;
            while (cur != null && guard++ < 20000)
            {
                visible.Add(cur);
                object nx = Prop(cur, "VisibleNext");
                if (nx == null || object.ReferenceEquals(nx, cur)) break;
                cur = nx;
            }
            st.BuildVisible = visible.Count;
            foreach (object n in visible)
            {
                try
                {
                    if (diagnosticsMode >= 2 && Interlocked.Increment(ref diagnosticNodeLines) <= 5000)
                        Trace("NODE_DIAG type=" + n.GetType().FullName + " monitorable=" + Prop(n, "IsMonitorable") + " name=" + Prop(n, "Text") + " uid=" + Prop(n, "UId") + " len=" + Prop(n, "TextLength"));
                    if (!(Prop(n, "IsMonitorable") is bool) || !(bool)Prop(n, "IsMonitorable")) continue;
                    if (n.GetType().Name != "SCLSymVar") continue;
                    st.BuildMonitorable++;
                    object ptr = Prop(n, "Text"); string source = ptr as string;
                    object uidObj = Prop(n, "UId"); if (uidObj == null) continue;
                    int uid = Convert.ToInt32(uidObj);
                    int len = Convert.ToInt32(Prop(n, "TextLength"));
                    Point end = Edge(n, len, "Right", tree, handler);
                    // The native parse tree contains the whole document, while
                    // TIA only publishes live debug values for occurrences in
                    // the editor viewport. Offscreen variables are neither
                    // rendering failures nor evidence of an incomplete frame;
                    // counting them as failures suppressed valid scroll paints.
                    Rectangle clip = Rectangle.Round(g.ClipBounds);
                    // Bottom/right are exclusive pixel edges. TIA can keep a
                    // node whose baseline sits exactly at Bottom+1 in the
                    // visible list, while no live value is published for it.
                    // Counting that off-viewport row as an incomplete value
                    // suppressed every frame of a fully populated viewport.
                    if (end.X < clip.Left - 2 || end.X >= clip.Right
                        || end.Y < clip.Top - 2 || end.Y >= clip.Bottom)
                    {
                        st.BuildOffscreen++;
                        continue;
                    }
                    string rawOutput, kind;
                    bool gotNativeValue = NativeValue(dm, out rawOutput, out kind, uid);
                    bool arrayFallback = false;
                    if (!gotNativeValue)
                    {
                        arrayFallback = NativeArrayElementValue(dm, n, out rawOutput, out kind);
                        gotNativeValue = arrayFallback;
                    }
                    if (arrayFallback)
                    {
                        st.BuildArrayResolved++;
                        if (diagnosticsMode >= 1 && Interlocked.Increment(ref arrayValueResolved) <= 100)
                            Trace("VALUE_ARRAY_RESOLVED uid=" + uid + " name=" + source + " kind=" + kind + " raw=" + rawOutput);
                    }
                    if (!gotNativeValue)
                    {
                        st.BuildValueFailures++;
                        if (st.BuildFailureUids.Length < 160)
                            st.BuildFailureUids += (st.BuildFailureUids.Length == 0 ? "" : ",") + uid;
                        if (st.BuildFailureDetails.Length < 1400)
                            st.BuildFailureDetails += (st.BuildFailureDetails.Length == 0 ? "" : " | ")
                                + "uid=" + uid + " name=" + source + " row=" + end.Y + " " + NativeFailureReason(dm, uid);
                        if (diagnosticsMode >= 2)
                            Trace("VALUE_DIAG_FAIL uid=" + uid + " name=" + source + " row=" + end.Y + " " + NativeFailureReason(dm, uid));
                        if (diagnosticsMode >= 2 && (source == "arrInt" || source == "arrReal"))
                            ArrayFieldProbe(dm, n, tree);
                        // Keep painting already available scalar readouts.
                        // Reuse only the last value actually returned by the
                        // native debugger for this exact variable UId; never
                        // synthesize a value or copy one from another row.
                        if (!st.LastRaw.TryGetValue(uid, out rawOutput)
                            || !st.LastKind.TryGetValue(uid, out kind))
                            continue;
                    }
                    else
                    {
                        st.LastRaw[uid] = rawOutput;
                        st.LastKind[uid] = kind;
                    }
                    Interlocked.Increment(ref valuesRead);
                    string value = DisplayValue(kind, rawOutput);
                    // Current operator request: every visible variable with
                    // a usable native value gets a read-only value box.
                    // STRING/WSTRING are no longer withheld: their measured
                    // ink sets the box width, and spans too wide for the
                    // editor viewport are rejected by the normal clip gate.
                    if (diagnosticsMode >= 2)
                        Trace("VALUE_DIAG_OK uid=" + uid + " name=" + source + " row=" + end.Y + " kind=" + kind + " raw=" + rawOutput + " value=" + value);
                    // Native Renderer geometry and Paint's glyph advance use
                    // different metrics in this TIA build. Use native geometry
                    // only to select the visible row; anchor on the actual
                    // PosString which paints this symbol, then use its right
                    // glyph boundary for the virtual segment.
                    List<object> run;
                    if (!TryMatchRun(tokens, source, used, end.Y, out run))
                    {
                        st.BuildAnchorFailures++;
                            if (st.BuildAnchorFailures <= 12)
                            {
                                StringBuilder td = new StringBuilder();
                                foreach (object tok in tokens)
                                {
                                    Point tp;
                                    try { tp = (Point)Prop(tok, "DrawLocationPX"); } catch { continue; }
                                    td.Append(" [").Append(Prop(tok, "StringToDraw") as string).Append("@").Append(tp.X).Append(",").Append(tp.Y).Append(" draw=").Append(Prop(tok, "DrawLocationPX")).Append("]");
                                }
                                Trace("NO_GLYPH_ANCHOR uid=" + uid + " type=" + n.GetType().Name + " source=" + source + " end=" + end + " clip=" + clip + " glyphs=" + tokens.Count + td);
                            }
                        continue;
                    }
                    object anchorToken = run[0];
                    object lastPiece = run[run.Count - 1];
                    foreach (object piece in run) used.Add(piece);
                    Point ap = (Point)Prop(anchorToken, "DrawLocationPX");
                    if (ap.X < 0 || ap.Y < 0) st.BuildUnusableRuns++;
                    int right = -1;
                    foreach (object tok in tokens)
                    {
                        Point p = (Point)Prop(tok, "DrawLocationPX");
                        Point lastX = (Point)Prop(lastPiece, "DrawLocationPX");
                        if (p.Y == ap.Y && p.X > lastX.X && (right < 0 || p.X < right)) right = p.X;
                    }
                    if (right < 0) right = ap.X + (int)Math.Ceiling(g.MeasureString(source, st.Font).Width);
                    string label = UsesContentWidth(kind) ? "" : WidthReference(kind, value);
                    int ink = Math.Max(MeasureInk(g, st, value), MeasureInk(g, st, label));
                    int pad = Math.Max(2, (int)Math.Round(st.LinePx * 0.15f));
                    int slotW = ink + 2 * pad + 2;
                    int gapPx = Math.Max(3, st.LinePx / 5);
                    Span s = new Span();
                    s.EndX = right; s.RowY = ap.Y; s.Uid = uid; s.Value = value; s.Kind = kind; s.Text = source; s.Raw = rawOutput;
                    s.RowHeight = st.LinePx;
                    // Latest operator decision: show the value itself, with no
                    // textual role prefix before the box. Keep the legacy span
                    // fields at zero so all existing layout/click arithmetic
                    // consistently places the box immediately after the gap.
                    s.PrefixWidth = 0;
                    s.PrefixGap = 0;
                    s.Width = slotW;
                    // DrawX is both the start of this value-only slot and of
                    // its box; Advance also covers the gap to a later slot.
                    s.Advance = s.Width + 2 * gapPx;
                    result.Add(s);
                }
                catch (Exception ex)
                {
                    long skipped = Interlocked.Increment(ref geometrySkips);
                    if (skipped <= 6) Trace("GEOMETRY_SKIP " + n.GetType().Name + ": " + ex.GetType().Name + ": " + ex.Message);
                }
            }
            result.Sort(delegate(Span a, Span b) { int c = a.RowY.CompareTo(b.RowY); return c != 0 ? c : a.EndX.CompareTo(b.EndX); });
            return result;
        }

        static void AddGlyphLists(List<object> dst, IEnumerable arrays)
        {
            if (arrays == null) return;
            foreach (object styleList in arrays) if (styleList != null) dst.Add(styleList);
        }

        // Native selection backgrounds are measured from the unmodified text
        // and painted before text. Extend only rectangles which span an inline
        // reservation, so the highlight follows the moved characters too.
        static void SelectionBackgroundPrefix(object __instance)
        {
            try
            {
                object view, tree, handler, dm;
                ResolveNative(__instance, out view, out tree, out handler, out dm);
                if (view == null) return;
                List<Span> spans = SpansForView(view);
                if (spans.Count == 0) return;
                IList rects = Field(__instance, "m_BackgroundSelectionBuffer") as IList;
                if (rects == null) return;
                for (int i = 0; i < rects.Count; i++)
                {
                    Rectangle r = (Rectangle)rects[i];
                    int origStart = r.X;
                    foreach (Span s in spans)
                        if (s.RowY == r.Y && origStart > s.EndX) origStart -= s.Advance;
                    int origEnd = origStart + r.Width, add = 0;
                    foreach (Span s in spans)
                        if (s.RowY == r.Y && origStart <= s.EndX && origEnd > s.EndX) add += s.Advance;
                    if (add != 0) { r.Width += add; rects[i] = r; }
                }
            }
            catch (Exception ex) { Error(ex); }
        }

        static void ShiftBuffer(IEnumerable buffers, List<Span> spans)
        {
            if (buffers == null) return;
            foreach (object item in buffers)
            {
                IEnumerable list = item as IEnumerable;
                if (list == null) continue;
                foreach (object ps in list)
                {
                    if (ps == null) continue;
                    Type pt = ps.GetType();
                    PropertyInfo posProp = pt.GetProperty("DrawLocationPX");
                    Point p = (Point)posProp.GetValue(ps, null);
                    int delta = 0;
                        foreach (Span s in spans)
                            if (s.RowY == p.Y && s.EndX <= p.X) delta += s.Advance;
                    if (delta != 0) posProp.SetValue(ps, new Point(p.X + delta, p.Y), null);
                }
            }
        }

        static bool ContainsRef(List<object> xs, object target)
        {
            foreach (object x in xs) if (object.ReferenceEquals(x, target)) return true;
            return false;
        }

        static ViewState StateForView(object view)
        {
            lock (Gate)
            {
                ViewState st;
                if (!views.TryGetValue(view, out st)) { st = new ViewState(); views[view] = st; }
                return st;
            }
        }
        static void DisposeState(ViewState st)
        {
            if (st == null) return;
            st.ClearInkArt();
            if (st.Font != null) { try { st.Font.Dispose(); } catch { } st.Font = null; }
            st.Spans = new List<Span>();
        }
        static void ClearLayouts()
        {
            lock (Gate)
            {
                foreach (ViewState st in views.Values)
                {
                    st.Spans = new List<Span>(); st.LastLayoutHash = 0;
                }
            }
        }
        static void HashValue(ref ulong h, long value)
        {
            unchecked { h ^= (ulong)value; h *= 1099511628211UL; }
        }
        static void HashText(ref ulong h, string text)
        {
            if (text == null) { HashValue(ref h, -1); return; }
            HashValue(ref h, text.Length);
            for (int i = 0; i < text.Length; i++) { HashValue(ref h, text[i]); }
        }
        static void Prefix(Graphics grfx, object __instance)
        {
            pending = null;
            Interlocked.Increment(ref prefixCalls);
            object view = null; ViewState st = null;
            try
            {
                if (!monitorEnabled) { ClearLayouts(); return; }
                if (grfx == null || __instance == null) return;
                object tree, handler, dm;
                ResolveNative(__instance, out view, out tree, out handler, out dm);
                if (view == null) return;
                st = StateForView(view);
                if (!SyncNativeTypography(view, st)) { Interlocked.Increment(ref blockedPaintCalls); return; }
                if (dm == null)
                {
                    if (!st.Suspended || st.SuspendReason != "debug-manager-unavailable")
                    {
                        st.Suspended = true; st.SuspendReason = "debug-manager-unavailable"; st.Spans = new List<Span>();
                        Log("VIEW_BLOCKED view=" + ViewId(view) + " reason=debug-manager-unavailable overlayPainted=false");
                    }
                    Interlocked.Increment(ref blockedPaintCalls);
                    return;
                }
                // TIA follows a full editor repaint with clipped auxiliary
                // repaints (for example only the right-hand invalidation
                // rectangle after the monitor pane refreshes). Those calls
                // contain only the glyph fragments inside that sub-rectangle
                // and their positions are already in the shifted glyph cache.
                // Rebuilding or shifting the buffer from this fragment drops
                // the remaining readouts and corrupts the next full frame.
                // Reuse the last authoritative geometry and draw it under the
                // auxiliary clip; the next full repaint does normal layout.
                Rectangle paintClip = Rectangle.Round(grfx.ClipBounds);
                DumpViewGeometry(view, paintClip, 0);
                Rectangle fullClip = st.LastAuthoritativeClip;
                Rectangle viewClient = Rectangle.Empty;
                Control viewControl = view as Control;
                if (viewControl != null) { try { viewClient = viewControl.ClientRectangle; } catch { } }
                // A newly attached copy can meet an auxiliary clipped paint
                // first. It has no previous authoritative rectangle to compare
                // against, so reject anything smaller than the whole native
                // text control instead of confirming a one-column layout.
                bool clippedFirst = st.Spans.Count == 0 && fullClip.IsEmpty && !viewClient.IsEmpty
                    && (paintClip.Width < viewClient.Width - 2 || paintClip.Height < viewClient.Height - 2);
                if (clippedFirst)
                {
                    Trace("CLIPPED_FIRST_PAINT view=" + ViewId(view) + " clip=" + paintClip + " client=" + viewClient + " action=wait-full-paint");
                    return;
                }
                bool clippedAuxiliary = st.Spans.Count > 0 && !fullClip.IsEmpty
                    && paintClip != fullClip
                    && paintClip.X >= fullClip.X && paintClip.Y >= fullClip.Y
                    && paintClip.Right <= fullClip.Right && paintClip.Bottom <= fullClip.Bottom
                    && (paintClip.X > fullClip.X || paintClip.Y > fullClip.Y);
                if (clippedAuxiliary)
                {
                    Interlocked.Increment(ref clippedAuxiliaryPaints);
                    Frame cachedFrame = new Frame();
                    cachedFrame.Graphics = grfx; cachedFrame.Font = st.Font; cachedFrame.LinePx = st.LinePx;
                    cachedFrame.Owner = st; cachedFrame.View = view; cachedFrame.Spans.AddRange(st.Spans);
                    IList cachedRects = Field(__instance, "m_BackgroundSelectionBuffer") as IList;
                    if (cachedRects != null)
                        foreach (object item in cachedRects) if (item is Rectangle) cachedFrame.Selected.Add((Rectangle)item);
                    pending = cachedFrame;
                    return;
                }
                IEnumerable normalArray = Field(__instance, "m_StringBufferNonFixedFont") as IEnumerable;
                IEnumerable selectedArray = Field(__instance, "m_StringBufferNonFixedFontSel") as IEnumerable;
                if (normalArray == null) normalArray = new ArrayList();
                if (selectedArray == null) selectedArray = new ArrayList();
                List<object> glyphLists = new List<object>();
                AddGlyphLists(glyphLists, normalArray);
                AddGlyphLists(glyphLists, selectedArray);
                // TIA also paints clipped auxiliary regions while the live
                // monitor refreshes. Those passes expose the same overlay
                // but have no text glyphs. They cannot invalidate the last
                // real layout or reposition any glyphs: doing so made the
                // compact layout log alternate between spans=25 and zero.
                // Leave the last accepted layout and native buffer untouched
                // for this non-text pass. A real all-text paint (including
                // one where the user removed every watched variable) still
                // goes through BuildSpans and updates or clears the layout.
                bool hasTextGlyph = false;
                foreach (object list in glyphLists)
                {
                    IEnumerable items = list as IEnumerable;
                    if (items == null) continue;
                    foreach (object token in items)
                        if (IsGlyphToken(token)) { hasTextGlyph = true; break; }
                    if (hasTextGlyph) break;
                }
                if (!hasTextGlyph)
                {
                    Interlocked.Increment(ref glyphlessPaintCalls);
                    return;
                }
                List<Span> spans = BuildSpans(__instance, grfx, view, tree, handler, dm, glyphLists, st);
                // TIA publishes the new viewport's debug values in several
                // steps after a scroll. Never commit those partial batches:
                // doing so briefly shifted only one or two boxes before the
                // complete frame arrived. Keep the native buffer intact and
                // paint no stale overlay until every visible scalar in the
                // frame has a live value. A permanently unavailable value
                // therefore falls back to native text instead of leaving a
                // partial or pinned layout.
                if (st.BuildValueFailures > 0)
                {
                    Interlocked.Increment(ref incompleteValuePaints);
                    st.ConsecutiveIncompleteValuePaints++;
                    Interlocked.Increment(ref suppressedIncompletePaints);
                    Trace("INCOMPLETE_VALUE_PAINT view=" + ViewId(view) + " count=" + st.ConsecutiveIncompleteValuePaints
                        + " failures=" + st.BuildValueFailures + " uids=" + st.BuildFailureUids
                        + " details={" + st.BuildFailureDetails + "}"
                        + " action=draw-available-and-last-native-values");
                }
                st.ConsecutiveIncompleteValuePaints = 0;
                st.LastAuthoritativeClip = paintClip;
                // Determine per-row shifts before changing positions. An
                // anchor inside the clip is not sufficient: earlier inline
                // slots on the same row push later ones to the right. Accept
                // a span only when its final prefix and value boxes fit
                // completely in the real paint clip. Rejected spans neither
                // reserve space nor enter the click map or paint frame.
                Rectangle layoutClip = Rectangle.Round(grfx.ClipBounds);
                Dictionary<int, int> rowShift = new Dictionary<int, int>();
                List<Span> accepted = new List<Span>();
                foreach (Span s in spans)
                {
                    int before; rowShift.TryGetValue(s.RowY, out before);
                    int gapPx = Math.Max(3, st.LinePx / 5);
                    int drawX = s.EndX + before + gapPx;
                    // Advance = prefix + prefix gap + value width + two
                    // inter-slot gaps. The actual drawn right edge excludes
                    // the trailing gap after this slot.
                    int drawnRight = drawX + s.Advance - 2 * gapPx;
                    // Use the value box's real vertical extent. A row on the
                    // last usable line (RowY=238, LinePx=17) ends exactly at
                    // clip.Bottom=254 and is visible; RowY+RowHeight would
                    // be one pixel too strict and discard it.
                    int boxTop = s.RowY + 1;
                    int boxBottom = boxTop + Math.Max(4, s.RowHeight - 2);
                    if (drawX < layoutClip.Left || drawnRight > layoutClip.Right
                        || boxTop < layoutClip.Top || boxBottom > layoutClip.Bottom)
                    {
                        st.BuildClipRejected++;
                        continue;
                    }
                    s.DrawX = drawX;
                    rowShift[s.RowY] = before + s.Advance;
                    accepted.Add(s);
                }
                if (accepted.Count > 0)
                {
                    ShiftBuffer(normalArray, accepted);
                    ShiftBuffer(selectedArray, accepted);
                }
                st.Spans = new List<Span>(accepted);
                if (accepted.Count > 0)
                {
                    Frame f = new Frame();
                    f.Graphics = grfx; f.Font = st.Font; f.LinePx = st.LinePx; f.Owner = st; f.View = view; f.Spans.AddRange(accepted);
                    IList selectedRects = Field(__instance, "m_BackgroundSelectionBuffer") as IList;
                    if (selectedRects != null)
                        foreach (object item in selectedRects) if (item is Rectangle) f.Selected.Add((Rectangle)item);
                    pending = f;
                }
                // Numeric layout identity changes only when geometry/value
                // changes, never merely because the native control repainted.
                ulong hash = 14695981039346656037UL;
                foreach (Span s in accepted)
                {
                    HashValue(ref hash, s.EndX); HashValue(ref hash, s.RowY); HashValue(ref hash, s.DrawX);
                    HashValue(ref hash, s.Width); HashValue(ref hash, s.Advance); HashValue(ref hash, s.Uid);
                    // Value flips alone are not layout changes. Width and
                    // advance above already capture any geometry consequence.
                    HashText(ref hash, s.Kind);
                }
                if (hash != st.LastLayoutHash)
                {
                    st.LastLayoutHash = hash; st.LayoutChanges++;
                    Interlocked.Increment(ref layoutChanges);
                    Log("LAYOUT_SUMMARY view=" + ViewId(view) + " spans=" + accepted.Count + " clipReject=" + st.BuildClipRejected + " linePx=" + st.LinePx
                        + " fontPt=" + st.Font.SizeInPoints.ToString("0.###", CultureInfo.InvariantCulture)
                        + " hash=" + hash.ToString("X16", CultureInfo.InvariantCulture) + " changes=" + st.LayoutChanges
                        + " tokens=" + st.BuildTokens + " visible=" + st.BuildVisible + " vars=" + st.BuildMonitorable
                        + " offscreen=" + st.BuildOffscreen + " nonInline=" + st.BuildNonInline
                        + " valFail=" + st.BuildValueFailures + " arrayValues=" + st.BuildArrayResolved + " anchorFail=" + st.BuildAnchorFailures
                        + " badRun=" + st.BuildUnusableRuns + " clip=" + st.BuildClip + " client=" + viewClient + " long=" + st.BuildLongSample + " sample=" + st.BuildSample);
                    if (diagnosticsMode >= 2)
                    {
                        StringBuilder sig = new StringBuilder("REFLOW_LAYOUT");
                        foreach (Span s in accepted) sig.Append(" [uid=").Append(s.Uid).Append(",kind=").Append(s.Kind).Append(",row=").Append(s.RowY).Append(",anchor=").Append(s.EndX).Append(",draw=").Append(s.DrawX).Append(",width=").Append(s.Width).Append(",advance=").Append(s.Advance).Append(",raw=").Append(s.Raw).Append(",value=").Append(s.Value).Append("]");
                        Trace(sig.ToString());
                    }
                }
            }
            catch (Exception ex)
            {
                ReportFault("prefix", ex);
                if (st != null && view != null)
                {
                    // A failed layout cannot leave a half-shifted click map.
                    st.Spans = new List<Span>(); st.LastLayoutHash = 0;
                    st.Suspended = true; st.SuspendReason = "prefix-error"; st.ClearInkArt();
                    if (st.Font != null) { try { st.Font.Dispose(); } catch { } st.Font = null; }
                    Log("VIEW_BLOCKED view=" + ViewId(view) + " reason=prefix-error overlayPainted=false");
                }
                pending = null;
            }
        }

        static List<Span> SpansForView(object view)
        {
            if (view == null) return new List<Span>();
            ViewState st;
            lock (Gate) { if (!views.TryGetValue(view, out st)) return new List<Span>(); }
            lock (st) { return new List<Span>(st.Spans); }
        }

        static int OverlayBase(object tv, string prop, string padding)
        {
            object ov = Prop(tv, "EditOverlay");
            if (ov == null) return 0;
            object a = Prop(ov, prop), b = Prop(ov, padding);
            return (a == null ? 0 : Convert.ToInt32(a)) + (b == null ? 0 : Convert.ToInt32(b));
        }

        // Native caret coordinates are absolute in the text-view client area;
        // paint glyph positions are relative to the native overlay. Apply the
        // SAME virtual segment reservation to caret pixels as to painted glyphs.
        static void ForwardCaret(object handler, ref Point result)
        {
            object tv = Field(handler, "m_TextViewCtrl");
            if (tv == null) return;
            List<Span> spans = SpansForView(tv);
            if (spans.Count == 0) return;
            int baseX = OverlayBase(tv, "LeftPX", "PaddingLeftPX"), baseY = OverlayBase(tv, "TopPX", "PaddingTopPX");
            int bx = result.X - baseX, by = result.Y - baseY, delta = 0;
            foreach (Span s in spans)
                if (Math.Abs(s.RowY - by) <= 1 && bx > s.EndX) delta += s.Advance;
            if (delta != 0) result = new Point(result.X + delta, result.Y);
        }

        static void InverseCaret(object handler, ref Point pixel)
        {
            object tv = Field(handler, "m_TextViewCtrl");
            if (tv == null) return;
            List<Span> spans = SpansForView(tv);
            if (spans.Count == 0) return;
            int baseX = OverlayBase(tv, "LeftPX", "PaddingLeftPX"), baseY = OverlayBase(tv, "TopPX", "PaddingTopPX");
            int bx = pixel.X - baseX, by = pixel.Y - baseY;
            int shifted = 0;
            bool onRow = false, hit = false;
            foreach (Span s in spans)
            {
                int rowHeight = s.RowHeight > 0 ? s.RowHeight : 17;
                if (by < s.RowY || by >= s.RowY + rowHeight) continue;
                onRow = true;
                int start = s.EndX + shifted;
                if (bx < start) break;
                if (bx < start + s.Advance) { bx = s.EndX; hit = true; break; }
                shifted += s.Advance;
            }
            if (!onRow || hit) { if (hit) pixel = new Point(baseX + bx, pixel.Y); return; }
            if (shifted != 0) pixel = new Point(baseX + bx - shifted, pixel.Y);
        }

        static void CaretForwardPostfix(object __instance, ref Point __result)
        {
            try { ForwardCaret(__instance, ref __result); } catch (Exception ex) { Error(ex); }
        }
        static void CaretInversePrefix(object __instance, ref Point ptPX, bool leftPosition, ref int lineOffsetPX)
        {
            try { InverseCaret(__instance, ref ptPX); } catch (Exception ex) { Error(ex); }
        }

        static void Rounded(GraphicsPath p, RectangleF r, float rad)
        {
            float d = rad * 2;
            if (r.Width <= d || r.Height <= d) { p.AddRectangle(r); return; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
        }

        static Color InkColor(string kind, string raw, bool selected)
        {
            if (selected) return Color.White;
            if (IsBoolKind(kind))
                return string.Equals((raw ?? "").Trim(), "TRUE", StringComparison.OrdinalIgnoreCase)
                    ? Color.FromArgb(0, 112, 62) : Color.FromArgb(180, 24, 34);
            // BOOL conveys state through green TRUE / red FALSE. Other types
            // follow the official monitor palette: black ink on amber-yellow.
            return Color.Black;
        }

        // Cache the immutable outlined glyphs and their ink bounds on the
        // view. Each repaint only positions that path; text shaping is not
        // repeated for every readout in every paint.
        static bool TryGlyphArt(Graphics g, ViewState st, string text, out GlyphArt art)
        {
            art = null;
            if (string.IsNullOrEmpty(text) || st.Font == null) { Interlocked.Increment(ref artMisses); return false; }
            float dpiY = g.DpiY;
            lock (st.InkArt)
            {
                if (Math.Abs(st.ArtDpiY - dpiY) < 0.01f && st.InkArt.TryGetValue(text, out art))
                { Interlocked.Increment(ref artHits); return true; }
                if (st.InkArt.Count >= MaxInkCacheEntries)
                {
                    foreach (GlyphArt a in st.InkArt.Values) a.Dispose();
                    st.InkArt.Clear(); st.InkWidths.Clear(); st.WidthVersion++; st.ArtDpiY = 0f;
                }
                GlyphArt made = new GlyphArt();
                try
                {
                    using (StringFormat fmt = new StringFormat(StringFormat.GenericTypographic)
                           { FormatFlags = StringFormatFlags.NoClip | StringFormatFlags.NoWrap })
                    {
                        float emPx = st.Font.SizeInPoints * dpiY / 72f;
                        made.Path = new GraphicsPath();
                        made.Path.AddString(text, st.Font.FontFamily, (int)st.Font.Style, emPx, PointF.Empty, fmt);
                        if (text.IndexOf('_') >= 0)
                            made.Path = RefineUnderscores(made.Path, emPx * 0.09f, 0.55f);
                        RectangleF inkBounds = made.Path.GetBounds();
                        if (inkBounds.Width <= 0f || inkBounds.Height <= 0f || float.IsNaN(inkBounds.Width) || float.IsNaN(inkBounds.Height))
                        { made.Dispose(); Interlocked.Increment(ref artMisses); return false; }
                        made.Width = inkBounds.Width; made.Height = inkBounds.Height; made.Ink = inkBounds;
                    }
                    art = made;
                    st.InkArt[text] = art; st.ArtDpiY = dpiY;
                    Interlocked.Increment(ref artMisses);
                    return true;
                }
                catch { made.Dispose(); Interlocked.Increment(ref artMisses); return false; }
            }
        }

        // GDI+ puts the underscore below the descender line. In a compact
        // value box that low, full-cell bar visually merges with neighbouring
        // digits (for example T#1h_2m_3s or 5_00). A large lift instead cuts
        // through the digits. Refine only wide, thin, lowest-quarter contours
        // from the real font outline: gently lift them and narrow them around
        // their own centre, leaving clear horizontal and vertical gaps. No
        // substitute character, invented value, advance change or document
        // edit is involved.
        static GraphicsPath RefineUnderscores(GraphicsPath path, float lift, float widthScale)
        {
            if (path == null || path.PointCount == 0) return path;
            PointF[] pts = path.PathPoints;
            byte[] types = path.PathTypes;
            RectangleF bounds = path.GetBounds();
            if (bounds.Height <= 0f) return path;
            bool moved = false;
            int start = -1;
            for (int i = 0; i < pts.Length; i++)
            {
                if ((types[i] & 7) == 0) start = i;
                bool end = (types[i] & 0x80) != 0;
                if (!end || start < 0) continue;
                float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
                for (int j = start; j <= i; j++)
                {
                    minX = Math.Min(minX, pts[j].X); maxX = Math.Max(maxX, pts[j].X);
                    minY = Math.Min(minY, pts[j].Y); maxY = Math.Max(maxY, pts[j].Y);
                }
                float uw = maxX - minX, uh = maxY - minY;
                // A wide, thin, closed contour in the lowest quarter is the
                // underscore, not a dot, comma, parentheses or mid-line dash.
                if (uw > 0f && uh > 0f && uw > uh * 3f && minY > bounds.Top + bounds.Height * 0.76f)
                {
                    float cx = (minX + maxX) * 0.5f;
                    for (int j = start; j <= i; j++)
                    {
                        pts[j].X = cx + (pts[j].X - cx) * widthScale;
                        pts[j].Y = Math.Max(0f, pts[j].Y - lift);
                    }
                    moved = true;
                }
                start = -1;
            }
            if (!moved) return path;
            GraphicsPath lifted = new GraphicsPath(pts, types, path.FillMode);
            path.Dispose();
            return lifted;
        }

        // Center the measured ink outline, not GDI+'s asymmetric line box.
        // The value is painted only by the overlay; the edit buffer stays intact.
        static bool DrawInkCentered(Graphics g, string text, ViewState st, Brush ink, RectangleF box)
        {
            GlyphArt art;
            if (!TryGlyphArt(g, st, text, out art) || art == null) return false;
            float dx = box.X + (box.Width - art.Width) / 2f - art.Ink.X;
            float dy = box.Y + (box.Height - art.Height) / 2f - art.Ink.Y;
            dx = (float)Math.Round(dx * 4f) / 4f; dy = (float)Math.Round(dy * 4f) / 4f;
            GraphicsState translateState = g.Save();
            try
            {
                using (Matrix move = new Matrix())
                {
                    move.Translate(dx, dy);
                    g.MultiplyTransform(move);
                    g.FillPath(ink, art.Path);
                }
            }
            finally { g.Restore(translateState); }
            return true;
        }

        static bool DrawInkLeft(Graphics g, string text, ViewState st, Brush ink, RectangleF box)
        {
            GlyphArt art;
            if (!TryGlyphArt(g, st, text, out art) || art == null) return false;
            float dx = box.X - art.Ink.X;
            float dy = box.Y + (box.Height - art.Height) / 2f - art.Ink.Y;
            dx = (float)Math.Round(dx * 4f) / 4f; dy = (float)Math.Round(dy * 4f) / 4f;
            GraphicsState translateState = g.Save();
            try
            {
                using (Matrix move = new Matrix())
                {
                    move.Translate(dx, dy);
                    g.MultiplyTransform(move);
                    g.FillPath(ink, art.Path);
                }
            }
            finally { g.Restore(translateState); }
            return true;
        }

        static void Postfix(Graphics grfx, object __instance)
        {
            Frame f = pending;
            pending = null;
            Interlocked.Increment(ref postfixCalls);
            if (f == null || grfx == null || f.Spans.Count == 0) return;
            ViewState st = f.Owner;
            if (st == null || st.Suspended || st.Font == null || !object.ReferenceEquals(st.Font, f.Font))
            {
                Interlocked.Increment(ref blockedPaintCalls);
                return;
            }
            try
            {
                GraphicsState state = grfx.Save();
                try
                {
                    grfx.SmoothingMode = SmoothingMode.AntiAlias;
                    grfx.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    // Operator-selected monitor palette: ordinary values use
                    // the sampled official amber-yellow (255,158,0) with
                    // black ink and a dark amber edge distinct from both the
                    // fill and TIA's white (or grey) editor. BOOL retains its
                    // restrained semantic green/red. Brushes and the reusable
                    // path are allocated once per paint, not per value.
                    // V55 palette: lighter gold and a closer warm edge keep
                    // ordinary values airy instead of reading as heavy amber
                    // chips. BOOL gets deeper, more legible semantic fills and
                    // inks while retaining a distinct outline.
                    using (SolidBrush amberWash = new SolidBrush(Color.FromArgb(255, 184, 0)))
                    using (SolidBrush greenWash = new SolidBrush(Color.FromArgb(187, 226, 201)))
                    using (SolidBrush redWash = new SolidBrush(Color.FromArgb(248, 196, 202)))
                    using (SolidBrush inkBlack = new SolidBrush(Color.Black))
                    using (SolidBrush inkGreen = new SolidBrush(Color.FromArgb(0, 66, 32)))
                    using (SolidBrush inkRed = new SolidBrush(Color.FromArgb(122, 10, 22)))
                    using (SolidBrush inkWhite = new SolidBrush(Color.White))
                    using (Pen edge = new Pen(Color.FromArgb(203, 132, 0), 1f))
                    using (GraphicsPath path = new GraphicsPath())
                    {
                        int h = Math.Max(4, f.LinePx - 2);
                        float radius = Math.Min(2.5f, h / 4f);
                        float stroke = Math.Max(1f, Math.Min(2.5f, f.LinePx / 20f));
                        float verticalInset = Math.Max(0.5f, Math.Min(2f, f.LinePx * 0.05f));
                        edge.Width = stroke;
                        foreach (Span s in f.Spans)
                        {
                            RectangleF box = new RectangleF(s.DrawX, s.RowY + 1, s.Width, h);
                            bool selected = false;
                            foreach (Rectangle sr in f.Selected)
                                if (sr.Y == s.RowY && sr.X <= box.X && sr.X + sr.Width >= box.X + box.Width) { selected = true; break; }
                            bool isBool = IsBoolKind(s.Kind);
                            bool trueValue = isBool && string.Equals((s.Value ?? "").Trim(), "TRUE", StringComparison.OrdinalIgnoreCase);
                            SolidBrush wash = selected ? null : (isBool ? (trueValue ? greenWash : redWash) : amberWash);
                            SolidBrush val = selected ? inkWhite : (isBool ? (trueValue ? inkGreen : inkRed) : inkBlack);
                            edge.Color = selected ? Color.White : (isBool ? (trueValue ? Color.FromArgb(0, 94, 47) : Color.FromArgb(151, 20, 32)) : Color.FromArgb(203, 132, 0));
                            path.Reset();
                            Rounded(path, box, radius);
                            // A selected inline readout is part of the selected
                            // text: reveal the native selection colour instead
                            // of punching an opaque paper-coloured hole in it.
                            if (!selected) grfx.FillPath(wash, path);
                            grfx.DrawPath(edge, path);
                            if (DrawInkCentered(grfx, s.Value, st, val,
                                new RectangleF(box.X + 2, box.Y + verticalInset, box.Width - 4, Math.Max(1f, box.Height - 2 * verticalInset))))
                                Interlocked.Increment(ref glyphsDrawn);
                            else Interlocked.Increment(ref glyphsClipped);
                        }
                    }
                }
                finally { grfx.Restore(state); }
                st.ConsecutiveDrawErrors = 0;
            }
            catch (Exception ex)
            {
                ReportFault("postfix", ex);
                st.ConsecutiveDrawErrors++;
                if (st.ConsecutiveDrawErrors >= 3 && !st.Suspended)
                {
                    SuspendTypography(st, f.View, "repeated-paint-errors=" + st.ConsecutiveDrawErrors);
                    Interlocked.Increment(ref blockedPaintCalls);
                }
            }
        }

        public static int Entry(string arg)
        {
            try
            {
                stateDir = Path.GetFullPath(arg);
                Directory.CreateDirectory(stateDir);
                // Re-entering the same assembly after Rollback must initialize
                // the log offset and diagnostic mode from the existing state.
                // A fresh state stays off until the toolbar control or the
                // explicit Start-EditorInline.ps1 -EnableMonitor is used.
                OpenLog(stateDir);
                toggleHot = false;
                togglePressed = false;
                monitorEnabled = File.Exists(Path.Combine(stateDir, "enabled.flag"));
                Log("START pid=" + System.Diagnostics.Process.GetCurrentProcess().Id + " version=" + PrototypeVersion + " enabled=" + (monitorEnabled ? "true" : "false"));
                Assembly ted = null;
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                    if (a.GetName().Name == "Siemens.Automation.CommonServices.TextEditor") { ted = a; break; }
                if (ted == null) throw new InvalidOperationException("TextEditor not loaded");
                Type overlay = ted.GetType("Siemens.Automation.CommonServices.TextEditor.View.EditOverlay", true);
                MethodInfo original = overlay.GetMethod("DrawStringBuffer", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new[] { typeof(Graphics) }, null);
                if (original == null) throw new MissingMethodException("DrawStringBuffer(Graphics)");
                // Retire earlier in-process experiments by Harmony owner id.
                // This restores the original paint method; no TIA file changes.
                foreach (string oldId in PatchIds)
                {
                    try { new Harmony(oldId).UnpatchAll(oldId); Log("RETIRED " + oldId); } catch (Exception rex) { Log("RETIRE_NOTE " + rex.Message); }
                }
                harmony = new Harmony(ActivePatchId);
                harmony.Patch(original,
                    prefix: new HarmonyMethod(typeof(NativeInlinePrototype).GetMethod("Prefix", BindingFlags.Static | BindingFlags.NonPublic)),
                    postfix: new HarmonyMethod(typeof(NativeInlinePrototype).GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic)));
                Log("PATCHED " + original.DeclaringType.FullName + "." + original.Name + " IL=" + original.GetMethodBody().GetILAsByteArray().Length);
                Assembly asm = ted;
                Type handlerType = asm.GetType("Siemens.Automation.CommonServices.TextEditor.View.PLICaretHandler", true);
                MethodInfo forward = handlerType.GetMethod("VirtualRCToPX", BindingFlags.Instance | BindingFlags.Public, null, new[] { typeof(Point) }, null);
                MethodInfo inverse = handlerType.GetMethod("PXToVirtualRC", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(Point), typeof(bool), typeof(int).MakeByRefType() }, null);
                if (forward == null || inverse == null) throw new MissingMethodException("caret coordinate methods");
                harmony.Patch(forward, postfix: new HarmonyMethod(typeof(NativeInlinePrototype).GetMethod("CaretForwardPostfix", BindingFlags.Static | BindingFlags.NonPublic)));
                harmony.Patch(inverse, prefix: new HarmonyMethod(typeof(NativeInlinePrototype).GetMethod("CaretInversePrefix", BindingFlags.Static | BindingFlags.NonPublic)));
                Log("PATCHED_CARET forward=" + forward.Name + " inverse=" + inverse.Name);
                Type overlayType = original.DeclaringType;
                MethodInfo background = overlayType.GetMethod("DrawBackgroundSelectionBuffer", BindingFlags.Instance | BindingFlags.NonPublic);
                if (background == null) throw new MissingMethodException("DrawBackgroundSelectionBuffer");
                harmony.Patch(background, prefix: new HarmonyMethod(typeof(NativeInlinePrototype).GetMethod("SelectionBackgroundPrefix", BindingFlags.Static | BindingFlags.NonPublic)));
                Log("PATCHED_SELECTION_BACKGROUND");
                DispatchUi(new System.Windows.Forms.MethodInvoker(delegate { AttachNativeToggle(); }));
                return 0;
            }
            catch (Exception ex)
            {
                try { File.AppendAllText(Path.Combine(arg, "editor-proto.log"), "ENTRY_ERROR " + ex + "\r\n"); } catch { }
                return 1;
            }
        }

        static void DispatchUi(System.Windows.Forms.MethodInvoker action)
        {
            try
            {
                Control ui = Control.FromHandle(System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle);
                if (ui == null) { Log("UI_HANDLE_UNAVAILABLE"); return; }
                if (ui.InvokeRequired) ui.BeginInvoke(action);
                else action();
            }
            catch (Exception ex) { Error(ex); }
        }

        static void FindSclToolbar(Control c)
        {
            try
            {
                if (sclToolbar != null) return;
                if (c.GetType().FullName == "Siemens.Automation.FrameApplication.WorkbenchFrame.Toolbar"
                    && string.Equals(Convert.ToString(Field(c, "m_Id")), "Siemens.Simatic.PlcLanguages.SCLEditor.ToolBar", StringComparison.Ordinal))
                {
                    object internalBar = Field(c, "m_ToolBarInternal");
                    nativeItemsSource = internalBar as IEnumerable;
                    if (nativeItemsSource != null) { sclToolbar = c; Log("TOOLBAR_HOST_WRAPPER type=" + c.GetType().FullName); return; }
                }
                foreach (Control child in c.Controls) FindSclToolbar(child);
            }
            catch (Exception ex) { Error(ex); }
        }

        static void AttachNativeToggle()
        {
            if (sclToolbar != null && !sclToolbar.IsDisposed) return;
            try
            {
                foreach (Form f in Application.OpenForms) { FindSclToolbar(f); if (sclToolbar != null) break; }
                if (sclToolbar == null) { Log("TOOLBAR_NOT_FOUND"); return; }
                DetachOldCopies(sclToolbar);
                sclToolbar.Paint += OnToolbarPaint;
                sclToolbar.MouseMove += OnToolbarMouseMove;
                sclToolbar.MouseDown += OnToolbarMouseDown;
                sclToolbar.MouseUp += OnToolbarMouseUp;
                sclToolbar.MouseLeave += OnToolbarMouseLeave;
                nativeTip = new ToolTip();
                nativeTip.ShowAlways = true;
                nativeTip.SetToolTip(sclToolbar, "实时值显示");
                UpdateToolbarLayout(sclToolbar);
                sclToolbar.Invalidate();
                Point screenButton = sclToolbar.PointToScreen(toggleBounds.Location);
                Rectangle screenHost = sclToolbar.RectangleToScreen(sclToolbar.ClientRectangle);
                Log("TOOLBAR_EMBEDDED type=" + sclToolbar.GetType().FullName + " client=" + sclToolbar.ClientSize + " screenHost=" + screenHost + " nativeRight=" + nativeRightEdge + " button=" + toggleBounds + " screenButton=" + screenButton + " gap=" + Math.Max(0, toggleBounds.Left - nativeRightEdge));
            }
            catch (Exception ex) { Error(ex); }
        }

        // Development hot-reload safety: older loaded copies cannot be
        // unloaded from this AppDomain, so call their own cleanup method to
        // remove toolbar-event subscriptions before installing this copy.
        static void DetachOldCopies(Control bar)
        {
            foreach (Assembly candidate in AppDomain.CurrentDomain.GetAssemblies())
            {
                string an = candidate.GetName().Name ?? "";
                // Never detach the copy executing this method. The old guard
                // named V21 explicitly; leaving it there made the first v23
                // hot upgrade detach itself and lose its toolbar subscription.
                if (!an.StartsWith("TiaStMonitor.EditorPrototype", StringComparison.Ordinal)
                    || an == typeof(NativeInlinePrototype).Assembly.GetName().Name) continue;
                try
                {
                    Type ot = candidate.GetType("TiaStMonitor.EditorPrototype.NativeInlinePrototype", false);
                    if (ot == null) continue;
                    FieldInfo sf = ot.GetField("sclToolbar", BindingFlags.Static | BindingFlags.NonPublic);
                    if (sf == null || !object.ReferenceEquals(sf.GetValue(null), bar)) continue;
                    MethodInfo dm = ot.GetMethod("DetachNativeToggle", BindingFlags.Static | BindingFlags.NonPublic);
                    if (dm == null) continue;
                    dm.Invoke(null, null);
                    Log("DETACHED_OLD_COPY " + an);
                }
                catch (Exception dex) { Log("DETACH_OLD_NOTE " + an + ": " + dex.Message); }
            }
        }

        static void UpdateToolbarLayout(Control bar)
        {
            int right = 0;
            IEnumerable items = nativeItemsSource;
            if (items != null)
            {
                foreach (object item in items)
                {
                    if (item == null) continue;
                    object b = Field(item, "m_Bounds");
                    if (!(b is Rectangle)) continue;
                    Rectangle bounds = (Rectangle)b;
                    object action = Field(item, "m_Action");
                    object visible = action == null ? null : Field(action, "m_Visible");
                    if (visible is bool && !(bool)visible) continue;
                    if (bounds.X < 0 || bounds.Width <= 0 || bounds.Height <= 0) continue;
                    if (bounds.Right > right) right = bounds.Right;
                }
            }
            nativeRightEdge = right;
            int size = 24;
            int x = bar.ClientSize.Width - size - 4;
            int afterNative = right > 0 ? right + 2 : 4;
            if (x < afterNative) x = Math.Min(bar.ClientSize.Width - size, afterNative);
            int y = Math.Max(0, (bar.ClientSize.Height - size) / 2);
            int relativeGap = Math.Max(0, x - right);
            if (right > 0) relativeGap = Math.Min(relativeGap, bar.ClientSize.Width - right - size - 4);
            Rectangle next = new Rectangle(x, y, size, size);
            toggleBounds = next;
            if (bar == sclToolbar) { /* topmost over native items only when no overlap */ }
            nativeTip.SetToolTip(bar, monitorEnabled ? "实时值显示：已启用（点击停用）" : "实时值显示：已停用（点击启用）");
        }

        static void DrawNativeToggle(Graphics g, Rectangle r)
        {
            if (g == null || r.Width < 16 || r.Height < 16) return;
            GraphicsState saved = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                // Normal OFF is icon-only on the toolbar's own surface, like
                // its native neighbours. Only interaction/selected states
                // add the native-style tinted square and outline.
                if (monitorEnabled || toggleHot)
                {
                    RectangleF box = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
                    Color paper = monitorEnabled
                        ? (toggleHot ? Color.FromArgb(191, 222, 255) : Color.FromArgb(211, 234, 255))
                        : (togglePressed ? Color.FromArgb(202, 222, 247) : Color.FromArgb(231, 242, 253));
                    Color border = monitorEnabled ? Color.FromArgb(30, 120, 215) : Color.FromArgb(121, 164, 211);
                    using (GraphicsPath outline = new GraphicsPath())
                    {
                        float rr = 2.5f;
                        outline.AddArc(box.X, box.Y, rr * 2, rr * 2, 180, 90);
                        outline.AddArc(box.Right - rr * 2, box.Y, rr * 2, rr * 2, 270, 90);
                        outline.AddArc(box.Right - rr * 2, box.Bottom - rr * 2, rr * 2, rr * 2, 0, 90);
                        outline.AddArc(box.X, box.Bottom - rr * 2, rr * 2, rr * 2, 90, 90);
                        outline.CloseFigure();
                        using (SolidBrush fill = new SolidBrush(paper)) g.FillPath(fill, outline);
                        using (Pen borderPen = new Pen(border, 1f)) g.DrawPath(borderPen, outline);
                    }
                }
                // Original vector mark: a pair of structured-text delimiters
                // enclosing indented statement strokes. Scale follows the slot.
                float k = r.Width / 24f;
                float ox = r.X + (r.Width - 24f * k) / 2f, oy = r.Y + (r.Height - 24f * k) / 2f;
                using (LinearGradientBrush blue = new LinearGradientBrush(
                    new PointF(ox, oy + 2f * k), new PointF(ox, oy + 22f * k),
                    Color.FromArgb(38, 48, 178), Color.FromArgb(56, 105, 235)))
                using (Pen glyphPen = new Pen(blue, 2.05f * k))
                {
                    glyphPen.StartCap = LineCap.Round; glyphPen.EndCap = LineCap.Round; glyphPen.LineJoin = LineJoin.Round;
                    using (GraphicsPath left = new GraphicsPath())
                    using (GraphicsPath right = new GraphicsPath())
                    {
                        PointF[] lp = {
                            new PointF(ox+8f*k,oy+3f*k), new PointF(ox+6.2f*k,oy+3f*k), new PointF(ox+5.5f*k,oy+4.7f*k), new PointF(ox+5.5f*k,oy+8.3f*k),
                            new PointF(ox+5.5f*k,oy+10.7f*k), new PointF(ox+4.7f*k,oy+12f*k), new PointF(ox+3.2f*k,oy+12f*k),
                            new PointF(ox+4.7f*k,oy+12f*k), new PointF(ox+5.5f*k,oy+13.3f*k), new PointF(ox+5.5f*k,oy+15.7f*k),
                            new PointF(ox+5.5f*k,oy+19.3f*k), new PointF(ox+6.2f*k,oy+21f*k), new PointF(ox+8f*k,oy+21f*k)
                        };
                        left.AddBeziers(lp);
                        PointF[] rp = {
                            new PointF(ox+16f*k,oy+3f*k), new PointF(ox+17.8f*k,oy+3f*k), new PointF(ox+18.5f*k,oy+4.7f*k), new PointF(ox+18.5f*k,oy+8.3f*k),
                            new PointF(ox+18.5f*k,oy+10.7f*k), new PointF(ox+19.3f*k,oy+12f*k), new PointF(ox+20.8f*k,oy+12f*k),
                            new PointF(ox+19.3f*k,oy+12f*k), new PointF(ox+18.5f*k,oy+13.3f*k), new PointF(ox+18.5f*k,oy+15.7f*k),
                            new PointF(ox+18.5f*k,oy+19.3f*k), new PointF(ox+17.8f*k,oy+21f*k), new PointF(ox+16f*k,oy+21f*k)
                        };
                        right.AddBeziers(rp);
                        g.DrawPath(glyphPen, left); g.DrawPath(glyphPen, right);
                        // Three staggered statements read as structured source,
                        // deliberately no letters, logo, pulse or gauge.
                        g.DrawLine(glyphPen, ox + 9.2f*k, oy + 8.0f*k, ox + 14.8f*k, oy + 8.0f*k);
                        g.DrawLine(glyphPen, ox + 9.2f*k, oy + 12.0f*k, ox + 14.8f*k, oy + 12.0f*k);
                        g.DrawLine(glyphPen, ox + 9.2f*k, oy + 16.0f*k, ox + 13.2f*k, oy + 16.0f*k);
                    }
                }
            }
            finally { g.Restore(saved); }
        }

        static void OnToolbarPaint(object sender, PaintEventArgs e)
        {
            try
            {
                Control bar = sender as Control;
                if (bar == null) return;
                UpdateToolbarLayout(bar);
                DrawNativeToggle(e.Graphics, toggleBounds);
            }
            catch (Exception ex) { Error(ex); }
        }

        static void OnToolbarMouseMove(object sender, MouseEventArgs e)
        {
            bool hot = toggleBounds.Contains(e.Location);
            if (hot == toggleHot) return;
            toggleHot = hot;
            Control bar = sender as Control;
            if (bar != null) bar.Invalidate(toggleBounds);
        }

        static void OnToolbarMouseLeave(object sender, EventArgs e)
        {
            if (!toggleHot && !togglePressed) return;
            toggleHot = false; togglePressed = false;
            Control bar = sender as Control;
            if (bar != null) bar.Invalidate(toggleBounds);
        }

        static void OnToolbarMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !toggleBounds.Contains(e.Location)) return;
            togglePressed = true;
            monitorEnabled = !monitorEnabled;
            lock (Gate) pending = null;
            ClearLayouts();
            Control bar = sender as Control;
            if (bar != null) { UpdateToolbarLayout(bar); bar.Invalidate(toggleBounds); }
            RepaintNative(bar);
            Important("MONITOR_TOGGLE enabled=" + (monitorEnabled ? "true" : "false") + " x=" + e.X + " y=" + e.Y);
        }

        static void OnToolbarMouseUp(object sender, MouseEventArgs e)
        {
            if (!togglePressed) return;
            togglePressed = false;
            Control bar = sender as Control;
            if (bar != null) bar.Invalidate(toggleBounds);
        }

        static void RepaintNative(Control bar)
        {
            foreach (Form form in Application.OpenForms)
            {
                if (form.IsDisposed) continue;
                form.Invalidate(true);
                form.Update();
            }
            if (bar != null && !bar.IsDisposed) bar.Invalidate(toggleBounds);
        }

        static void DetachNativeToggle()
        {
            Control bar = sclToolbar;
            if (bar != null)
            {
                try
                {
                    bar.Paint -= OnToolbarPaint;
                    bar.MouseMove -= OnToolbarMouseMove;
                    bar.MouseDown -= OnToolbarMouseDown;
                    bar.MouseUp -= OnToolbarMouseUp;
                    bar.MouseLeave -= OnToolbarMouseLeave;
                    if (nativeTip != null) nativeTip.Dispose();
                    nativeTip = null;
                    if (!bar.IsDisposed) bar.Invalidate();
                }
                catch { }
            }
            sclToolbar = null;
            nativeItemsSource = null;
            toggleBounds = Rectangle.Empty;
        }

        // Restore the original native methods in this TIA process. No file or
        // project state is touched. Inject this same assembly with Entry point
        // Rollback (instead of Entry) to stop the demonstration without exit.
        public static int Rollback(string arg)
        {
            try
            {
                OpenLog(arg);
                Important("ROLLBACK_BEGIN version=" + PrototypeVersion);
                foreach (string id in PatchIds)
                {
                    try { new Harmony(id).UnpatchAll(id); Important("ROLLBACK_OWNER " + id); }
                    catch (Exception ex) { Important("ROLLBACK_NOTE " + id + ": " + ex.Message); }
                }
                monitorEnabled = false;
                ClearLayouts();
                DispatchUi(new System.Windows.Forms.MethodInvoker(delegate
                {
                    DetachNativeToggle();
                    foreach (Form form in Application.OpenForms) if (!form.IsDisposed) form.Invalidate(true);
                    // No patched paint or caret callback can reference these
                    // faces after UnpatchAll and the repaint have completed.
                    DumpHealth("rollback");
                    lock (Gate)
                    {
                        foreach (ViewState st in views.Values) DisposeState(st);
                        views.Clear(); faults.Clear(); observedValues.Clear();
                    }
                }));
                Important("ROLLBACK_DONE");
                return 0;
            }
            catch (Exception ex)
            {
                try { AppendLog("ROLLBACK_ERROR " + ex); } catch { }
                return 1;
            }
        }
    }
}
