using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace TiaStMonitor.V20
{
    internal sealed class SpanInfo
    {
        public int EndX, RowY, DrawX, Width, Advance, Uid, RowHeight;
        public string Value, Kind, Text, Raw;
        public object DebugItem;
        public float GfxM11 = 1, GfxM12, GfxM21, GfxM22 = 1, GfxDx, GfxDy;
        public int DrawnRight { get { return DrawX + Width; } }
    }

    internal sealed class FrameInfo
    {
        public Graphics Graphics;
        public Font Font;
        public int LinePx;
        public List<SpanInfo> Spans = new List<SpanInfo>();
        public List<Rectangle> Selected = new List<Rectangle>();
    }

    internal sealed class ViewState
    {
        public sealed class EdgeEntry
        {
            public int Length;
            public string Text;
            public Point Edge;
        }
        public Font Font;
        public string TypographyKey = "";
        public string SuspendReason = "";
        public bool Suspended;
        public int LinePx;
        public List<SpanInfo> Spans = new List<SpanInfo>();
        public readonly Dictionary<string, int> InkWidths = new Dictionary<string, int>(StringComparer.Ordinal);
        public Rectangle LastClip = Rectangle.Empty;
        public int BuildFailures;
        public int BuildMonitorable;
        public int BuildAnchorFailures;
        public string FailureDetails = "";
        public readonly Dictionary<int, List<object>> DetailLines = new Dictionary<int, List<object>>();
        public readonly List<int> DetailKeys = new List<int>();
        public readonly List<object> DetailItems = new List<object>();
        public readonly Dictionary<object, EdgeEntry> EdgeCache = new Dictionary<object, EdgeEntry>(new ViewRefComparer());
        public readonly List<SpanInfo> SpanPool0 = new List<SpanInfo>();
        public readonly List<SpanInfo> SpanPool1 = new List<SpanInfo>();
        public int BuildPool;
        public int CurrentPool;
        public readonly List<SpanInfo> BuildResult = new List<SpanInfo>();
        public readonly List<SpanInfo> AcceptedSpans = new List<SpanInfo>();
        public readonly Dictionary<int, int> RowShift = new Dictionary<int, int>();
        public LayoutEngine.FrameGlyphs Glyphs;
        public long GlyphInputSig;
        public FrameInfo Frame;
        public IntPtr TextHFont;
        public long EdgeSignature;
        public string DetailSig = "";
        public int DetailSigHash;
        public int DetailBuiltAt;

        public void Clear()
        {
            Spans = new List<SpanInfo>();
            LastClip = Rectangle.Empty;
            BuildFailures = 0;
            BuildAnchorFailures = 0;
            FailureDetails = "";
        }
    }

    internal static class LayoutEngine
    {
        const int MinLinePx = 8, MaxLinePx = 256;
        const double MaxFontPt = 200.0;
        [StructLayout(LayoutKind.Sequential)]
        struct SIZE { public int cx, cy; }
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetTextExtentPoint32W")]
        static extern bool GetTextExtentPoint32(IntPtr hdc, string text, int length, out SIZE size);
        [DllImport("gdi32.dll")]
        static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr obj);
        delegate object LineDetailGetter(object manager, int line);
        static readonly ConcurrentDictionary<Type, LineDetailGetter> DetailGetters = new ConcurrentDictionary<Type, LineDetailGetter>();

        static LineDetailGetter GetDetailGetter(object manager)
        {
            Type t = manager.GetType();
            LineDetailGetter getter;
            if (DetailGetters.TryGetValue(t, out getter)) return getter;
            getter = null;
            try
            {
                MethodInfo detail = t.GetMethod("GetDebugDetailNodes",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new Type[] { typeof(int) }, null);
                if (detail != null)
                {
                    ParameterExpression p1 = Expression.Parameter(typeof(object), "manager");
                    ParameterExpression p2 = Expression.Parameter(typeof(int), "line");
                    Expression call = Expression.Call(Expression.Convert(p1, t), detail, p2);
                    getter = Expression.Lambda<LineDetailGetter>(Expression.Convert(call, typeof(object)), p1, p2).Compile();
                }
            }
            catch { getter = null; }
            DetailGetters[t] = getter;
            return getter;
        }

        static List<object> CollectDetailItems(VisualContext ctx, ViewState st)
        {
            List<object> result = st.DetailItems;
            result.Clear();
            try
            {
                List<int> keys = st.DetailKeys;
                keys.Clear();
                bool haveRange = false;
                try
                {
                    object locObj = NativeReflection.Prop(ctx.View, "VisibleLocationRC");
                    object sizeObj = NativeReflection.Prop(ctx.View, "VisibleSizeRC");
                    if (locObj is Point && sizeObj is Size)
                    {
                        Point loc = (Point)locObj;
                        Size sz = (Size)sizeObj;
                        int first = loc.Y - 2;
                        int last = loc.Y + sz.Height + 2;
                        for (int ln = first; ln <= last; ln++)
                            keys.Add(ln);
                        haveRange = keys.Count > 0;
                    }
                }
                catch { }
                if (!haveRange)
                {
                    IDictionary main = NativeReflection.Call(ctx.DebugManager, "GetDebugNodes") as IDictionary;
                    if (main == null) return result;
                    foreach (DictionaryEntry de in main)
                    {
                        try { keys.Add(Convert.ToInt32(de.Key, CultureInfo.InvariantCulture)); }
                        catch { }
                    }
                }
                keys.Sort();
                int sigHash = 17;
                foreach (int k in keys) sigHash = unchecked(sigHash * 31 + k);
                // Always re-read fresh debug elements: cached DebugItem objects
                // can lag behind the live proxy values on fast-changing signals.
                if (true)
                {
#if PERF
                    Perf.DetailRebuilds++;
#endif
                    LineDetailGetter getter = GetDetailGetter(ctx.DebugManager);
                    foreach (List<object> old in st.DetailLines.Values) old.Clear();
                    if (getter != null)
                    {
                        foreach (int ln in keys)
                        {
                            List<object> lineItems;
                            if (!st.DetailLines.TryGetValue(ln, out lineItems))
                            {
                                lineItems = new List<object>();
                                st.DetailLines[ln] = lineItems;
                            }
                            try
                            {
                                IEnumerable elements = getter(ctx.DebugManager, ln) as IEnumerable;
                                if (elements != null)
                                {
                                    foreach (object el in elements)
                                    {
                                        if (el == null) continue;
                                        object it = NativeReflection.Prop(el, "DebugItem");
                                        if (it != null) lineItems.Add(it);
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                    st.DetailSigHash = sigHash;
                    st.DetailBuiltAt = Environment.TickCount;
                }
                foreach (int ln in keys)
                {
                    List<object> list;
                    if (st.DetailLines.TryGetValue(ln, out list)) result.AddRange(list);
                }
            }
            catch (Exception ex) { Log.Error("detail-collect", ex); }
            return result;
        }

        static bool ReadProxy(object proxy, out string proxyValue, out string proxyKind)
        {
            proxyValue = null;
            proxyKind = null;
            try
            {
                bool status;
                if (!NativeReflection.PropBool(proxy, "StatusValid", out status) || !status) return false;
                int age;
                if (!NativeReflection.PropInt(proxy, "Age", out age) || age < 0 || age > 1) return false;
                if (!NativeReflection.FieldString(proxy, "m_OutputString", out proxyValue)
                    || string.IsNullOrEmpty(proxyValue))
                {
                    if (!NativeReflection.PropString(proxy, "OutputString", out proxyValue)
                        || string.IsNullOrEmpty(proxyValue)) return false;
                }
                proxyKind = Convert.ToString(NativeReflection.Prop(proxy, "DataType"));
                if (string.IsNullOrEmpty(proxyKind) || ValueFormat.KindKey(proxyKind) == "void") return false;
                return true;
            }
            catch { return false; }
        }

        static bool ResolveDisplayValue(VisualContext ctx, ViewState st, object item, int uid, bool itemValid,
            out string value, out string kind)
        {
            value = null;
            kind = null;
            try
            {
                // Read the live proxy and the live DebugItem output on every frame.
                // Value text/types are never cached so TIA's newest display and
                // change-arrow decoration always win.
                string firstValue = null, firstKind = null;
                object container = NativeReflection.Prop(ctx.DebugManager, "DebugValueContainer");
                IDictionary values = container == null ? null : NativeReflection.Prop(container, "DebugValues") as IDictionary;
                if (values != null && uid >= 0 && values.Contains(uid))
                {
                    IDictionary modes = values[uid] as IDictionary;
                    if (modes != null)
                    {
                        string fallbackValue = null, fallbackKind = null;
                        foreach (DictionaryEntry mode in modes)
                        {
                            object proxy = mode.Value;
                            if (proxy == null) continue;
                            string pv, pk;
                            if (!ReadProxy(proxy, out pv, out pk)) continue;
                            if (string.Equals(Convert.ToString(mode.Key), "ReadAccess", StringComparison.Ordinal))
                            {
                                firstValue = pv;
                                firstKind = pk;
                                break;
                            }
                            if (fallbackValue == null) { fallbackValue = pv; fallbackKind = pk; }
                        }
                        if (firstValue == null) { firstValue = fallbackValue; firstKind = fallbackKind; }
                    }
                }
                string display = null;
                if (itemValid)
                {
                    if (!NativeReflection.PropString(item, "OutputString", out display))
                        display = NativeReflection.Prop(item, "OutputString") as string;
                }
                if (itemValid && !string.IsNullOrEmpty(display)) { value = display; kind = firstKind; }
                else if (firstValue != null) { value = firstValue; kind = firstKind; }
                else return false;
#if PERF
                if (firstValue != null && display != null && !string.Equals(firstValue, display, StringComparison.Ordinal))
                    Log.Write("MISMATCH uid=" + uid + " proxy=[" + firstValue + "] item=[" + display + "]");
#endif
                if (string.IsNullOrEmpty(kind))
                {
                    string trimmed = value.Trim();
                    kind = string.Equals(trimmed, "TRUE", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(trimmed, "FALSE", StringComparison.OrdinalIgnoreCase) ? "bool" : "native";
                }
                if (ValueFormat.IsBoolKind(kind)) kind = "bool";
                bool scalar = ValueFormat.IsScalarKind(kind);
                if (!scalar && !(kind == "native" && itemValid)) return false;
                return !string.IsNullOrEmpty(value);
            }
            catch { return false; }
        }

        public static bool SyncTypography(object view, ViewState st)
        {
            Font native = null;
            try { native = NativeReflection.Prop(view, "ScaledFont") as Font; } catch { }
            if (native == null) { Suspend(st, view, "native-font-unavailable"); return false; }
            double pt;
            int line;
            try
            {
                pt = native.SizeInPoints;
                object rawLine = NativeReflection.Prop(view, "LineHeightTotalPX");
                if (rawLine == null) { Suspend(st, view, "line-height-unavailable"); return false; }
                line = Convert.ToInt32(rawLine, CultureInfo.InvariantCulture);
            }
            catch { Suspend(st, view, "metrics-unreadable"); return false; }
            if (double.IsNaN(pt) || double.IsInfinity(pt) || pt < 0.1 || pt > MaxFontPt)
            { Suspend(st, view, "font-out-of-limits"); return false; }
            if (line < MinLinePx || line > MaxLinePx)
            { Suspend(st, view, "line-out-of-limits:" + line); return false; }

            string key;
            try
            {
                key = string.Format(CultureInfo.InvariantCulture, "{0}|{1:0.###}|{2}|{3}",
                    native.FontFamily.Name, pt, line, NativeReflection.Prop(view, "CharSizePX") ?? "?");
            }
            catch { Suspend(st, view, "metrics-format-error"); return false; }

            if (st.Font == null || st.Suspended || st.TypographyKey != key)
            {
                Font next;
                try { next = new Font(native.FontFamily, (float)pt, FontStyle.Regular, GraphicsUnit.Point); }
                catch { Suspend(st, view, "overlay-face-unavailable"); return false; }
                if (next.SizeInPoints < 0.1f) { next.Dispose(); Suspend(st, view, "overlay-face-invalid"); return false; }
                Font old = st.Font;
                st.Font = next;
                IntPtr newHFont = IntPtr.Zero;
                try { newHFont = next.ToHfont(); } catch { }
                if (st.TextHFont != IntPtr.Zero) { try { DeleteObject(st.TextHFont); } catch { } }
                st.TextHFont = newHFont;
                st.TypographyKey = key;
                st.LinePx = line;
                st.Suspended = false;
                st.SuspendReason = "";
                st.InkWidths.Clear();
                st.Spans = new List<SpanInfo>();
                st.LastClip = Rectangle.Empty;
                if (old != null) { try { old.Dispose(); } catch { } }
            }
            return true;
        }

        static void Suspend(ViewState st, object view, string reason)
        {
            bool changed = !st.Suspended || st.SuspendReason != reason;
            st.Suspended = true;
            st.SuspendReason = reason;
            st.Spans = new List<SpanInfo>();
            st.LastClip = Rectangle.Empty;
            st.InkWidths.Clear();
            st.TypographyKey = "";
            st.LinePx = 0;
            if (st.Font != null) { try { st.Font.Dispose(); } catch { } st.Font = null; }
            if (st.TextHFont != IntPtr.Zero) { try { DeleteObject(st.TextHFont); } catch { } st.TextHFont = IntPtr.Zero; }
            if (changed) Log.Write("TYPOGRAPHY_BLOCKED view=" + NativeReflection.ViewId(view) + " reason=" + reason);
        }

        public static bool IsGlyphToken(object token)
        {
            string s = NativeReflection.Prop(token, "StringToDraw") as string;
            return !string.IsNullOrEmpty(s);
        }

        public static bool HasTextGlyph(object normalBuffers, object selectedBuffers)
        {
            return HasGlyphInBuffers(normalBuffers) || HasGlyphInBuffers(selectedBuffers);
        }

            static bool HasGlyphInBuffers(object buffers)
            {
                IList outer = buffers as IList;
                if (outer != null)
                {
                    for (int oi = 0; oi < outer.Count; oi++)
                    {
                        IList list = outer[oi] as IList;
                        if (list == null) continue;
                        for (int i = 0; i < list.Count; i++) if (IsGlyphToken(list[i])) return true;
                    }
                    return false;
                }
                IEnumerable outerEnum = buffers as IEnumerable;
                if (outerEnum == null) return false;
                foreach (object styleList in outerEnum)
                {
                    IEnumerable list = styleList as IEnumerable;
                    if (list == null) continue;
                    foreach (object token in list) if (IsGlyphToken(token)) return true;
                }
                return false;
            }

        internal sealed class GlyphInfo
        {
            public object Token;
            public Point Pos;
            public string Text;
        }

        internal sealed class RowInfo
        {
            public int Y;
            public List<GlyphInfo> Glyphs = new List<GlyphInfo>();
            public string Text = "";
            public int[] Starts;
            public int[] Ends;
            public bool[] Used;

            public void ResetUsed()
            {
                if (Used != null) Array.Clear(Used, 0, Used.Length);
            }

            public int FindTokenAt(int charPos)
            {
                int lo = 0, hi = Glyphs.Count - 1;
                while (lo <= hi)
                {
                    int mid = (lo + hi) >> 1;
                    if (charPos < Starts[mid]) hi = mid - 1;
                    else if (charPos >= Ends[mid]) lo = mid + 1;
                    else return mid;
                }
                return -1;
            }

            static bool IsWordChar(char c)
            {
                return char.IsLetterOrDigit(c) || c == '_' || c == '#' || c == '.';
            }

            public bool TryMatch(string source, out int first, out int last)
            {
                first = last = -1;
                if (string.IsNullOrEmpty(source) || Glyphs.Count == 0) return false;
                string trimmed = source.Length >= 2 && source[0] == '"' && source[source.Length - 1] == '"'
                    ? source.Substring(1, source.Length - 2) : source;
                if (TryMatchNeedle(source, out first, out last)) return true;
                if (trimmed.Length > 0 && trimmed != source) return TryMatchNeedle(trimmed, out first, out last);
                return false;
            }

            bool TryMatchNeedle(string needle, out int first, out int last)
            {
                first = last = -1;
                if (string.IsNullOrEmpty(needle)) return false;
                int from = 0;
                while (from <= Text.Length - needle.Length)
                {
                    int pos = Text.IndexOf(needle, from, StringComparison.Ordinal);
                    if (pos < 0) break;
                    int endPos = pos + needle.Length;
                    int i = FindTokenAt(pos);
                    int j = FindTokenAt(endPos - 1);
                    if (i >= 0 && j >= i)
                    {
                        bool startOk = pos == 0 || !IsWordChar(Text[pos - 1]) || !IsWordChar(Text[pos]) || pos == Starts[i];
                        bool endOk = endPos == Text.Length || !IsWordChar(Text[endPos]) || !IsWordChar(Text[endPos - 1]) || endPos == Ends[j];
                        bool free = startOk && endOk;
                        if (free)
                        {
                            for (int k = i; k <= j; k++) if (Used[k]) { free = false; break; }
                        }
                        if (free)
                        {
                            for (int k = i; k <= j; k++) Used[k] = true;
                            first = i;
                            last = j;
                            return true;
                        }
                    }
                    from = pos + 1;
                }
                return false;
            }
        }

        internal sealed class FrameGlyphs
        {
            public readonly List<RowInfo> Rows = new List<RowInfo>();
            public long Signature;
            public int TokenCount;

            public RowInfo FindRow(int rowY)
            {
                for (int i = 0; i < Rows.Count; i++)
                    if (Math.Abs(Rows[i].Y - rowY) <= 1) return Rows[i];
                return null;
            }

            public static FrameGlyphs Build(object normalBuffers, object selectedBuffers)
            {
                List<GlyphInfo> raw = new List<GlyphInfo>();
                AddGlyphList(raw, normalBuffers);
                AddGlyphList(raw, selectedBuffers);
                raw.Sort(delegate(GlyphInfo a, GlyphInfo b)
                {
                    int c = a.Pos.Y.CompareTo(b.Pos.Y);
                    if (c != 0) return c;
                    c = a.Pos.X.CompareTo(b.Pos.X);
                    if (c != 0) return c;
                    return string.CompareOrdinal(a.Text, b.Text);
                });
                FrameGlyphs fg = new FrameGlyphs();
                RowInfo row = null;
                int lastX = int.MinValue;
                string lastText = null;
                GlyphInfo prev = null;
                for (int i = 0; i < raw.Count; i++)
                {
                    GlyphInfo g = raw[i];
                    if (prev != null && g.Pos == prev.Pos && string.Equals(g.Text, prev.Text, StringComparison.Ordinal)) continue;
                    prev = g;
                    if (row == null || Math.Abs(g.Pos.Y - row.Y) > 1)
                    {
                        row = new RowInfo();
                        row.Y = g.Pos.Y;
                        fg.Rows.Add(row);
                        lastX = int.MinValue;
                        lastText = null;
                    }
                    if (g.Pos.X <= lastX) continue;
                    row.Glyphs.Add(g);
                    lastX = g.Pos.X;
                    lastText = g.Text;
                }
                foreach (RowInfo r in fg.Rows)
                {
                    StringBuilder sb = new StringBuilder();
                    r.Starts = new int[r.Glyphs.Count];
                    r.Ends = new int[r.Glyphs.Count];
                    r.Used = new bool[r.Glyphs.Count];
                    for (int i = 0; i < r.Glyphs.Count; i++)
                    {
                        r.Starts[i] = sb.Length;
                        sb.Append(r.Glyphs[i].Text);
                        r.Ends[i] = sb.Length;
                    }
                    r.Text = sb.ToString();
                }
                unchecked
                {
                    ulong h = 1469598103934665603UL;
                    foreach (RowInfo r in fg.Rows)
                    {
                        h = (h ^ (ulong)r.Y) * 1099511628211UL;
                        foreach (GlyphInfo g in r.Glyphs)
                        {
                            h = (h ^ (ulong)g.Pos.X) * 1099511628211UL;
                            string text = g.Text;
                            for (int i = 0; i < text.Length; i++)
                                h = (h ^ text[i]) * 1099511628211UL;
                        }
                    }
                    fg.Signature = (long)h;
                }
#if PERF
                Perf.Tokens = raw.Count;
                Perf.Rows = fg.Rows.Count;
#endif
                return fg;
            }

            public static long ComputeInputSignature(object normalBuffers, object selectedBuffers, out int tokens)
            {
                unchecked
                {
                    ulong h = 1469598103934665603UL;
                    int count = 0;
                    HashBuffers(ref h, ref count, normalBuffers, 0);
                    HashBuffers(ref h, ref count, selectedBuffers, 1);
                    tokens = count;
                    return (long)h;
                }
            }

            static void HashBuffers(ref ulong h, ref int count, object buffers, int side)
            {
                IList outer = buffers as IList;
                if (outer != null)
                {
                    for (int oi = 0; oi < outer.Count; oi++)
                    {
                        IList list = outer[oi] as IList;
                        if (list == null) continue;
                        for (int i = 0; i < list.Count; i++) HashToken(ref h, ref count, list[i], side);
                    }
                    return;
                }
                IEnumerable outerEnum = buffers as IEnumerable;
                if (outerEnum == null) return;
                foreach (object styleList in outerEnum)
                {
                    IList list = styleList as IList;
                    if (list == null) continue;
                    for (int i = 0; i < list.Count; i++) HashToken(ref h, ref count, list[i], side);
                }
            }

            static void HashToken(ref ulong h, ref int count, object token, int side)
            {
                if (!IsGlyphToken(token)) return;
                Point pos;
                if (!NativeReflection.PropPoint(token, "DrawLocationPX", out pos))
                    pos = (Point)NativeReflection.Prop(token, "DrawLocationPX");
                string text;
                if (!NativeReflection.PropString(token, "StringToDraw", out text) || text == null) text = "";
                count++;
                unchecked
                {
                    h = (h ^ (ulong)side) * 1099511628211UL;
                    h = (h ^ (ulong)pos.X) * 1099511628211UL;
                    h = (h ^ (ulong)pos.Y) * 1099511628211UL;
                    h = (h ^ (ulong)text.GetHashCode()) * 1099511628211UL;
                }
            }

            static void AddGlyphList(List<GlyphInfo> result, object buffers)
            {
                IList outer = buffers as IList;
                if (outer != null)
                {
                    for (int oi = 0; oi < outer.Count; oi++)
                    {
                        IList list = outer[oi] as IList;
                        if (list == null) continue;
                        for (int i = 0; i < list.Count; i++) AddGlyphToken(result, list[i]);
                    }
                    return;
                }
                IEnumerable outerEnum = buffers as IEnumerable;
                if (outerEnum == null) return;
                foreach (object styleList in outerEnum)
                {
                    IList list = styleList as IList;
                    if (list == null) continue;
                    for (int i = 0; i < list.Count; i++) AddGlyphToken(result, list[i]);
                }
            }

            static void AddGlyphToken(List<GlyphInfo> result, object token)
            {
                if (!IsGlyphToken(token)) return;
                GlyphInfo g = new GlyphInfo();
                g.Token = token;
                Point pos;
                if (!NativeReflection.PropPoint(token, "DrawLocationPX", out pos))
                    pos = (Point)NativeReflection.Prop(token, "DrawLocationPX");
                g.Pos = pos;
                string text;
                if (!NativeReflection.PropString(token, "StringToDraw", out text)) text = NativeReflection.Prop(token, "StringToDraw") as string;
                g.Text = text;
                result.Add(g);
            }
        }

        [ThreadStatic] static StringFormat typographicFormat;

        static int TextWidth(Graphics g, string s, Font face, IntPtr hFont)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            if (hFont != IntPtr.Zero)
            {
                IntPtr hdc = IntPtr.Zero;
                try
                {
                    hdc = g.GetHdc();
                    IntPtr old = SelectObject(hdc, hFont);
                    SIZE sz;
                    bool ok = GetTextExtentPoint32(hdc, s, s.Length, out sz);
                    SelectObject(hdc, old);
                    if (ok) return Math.Max(0, sz.cx);
                }
                catch { }
                finally
                {
                    if (hdc != IntPtr.Zero) { try { g.ReleaseHdc(hdc); } catch { } }
                }
            }
            StringFormat f = typographicFormat;
            if (f == null)
            {
                f = new StringFormat(StringFormat.GenericTypographic);
                f.FormatFlags = StringFormatFlags.NoClip | StringFormatFlags.NoWrap;
                typographicFormat = f;
            }
            return (int)Math.Ceiling(g.MeasureString(s, face, 4000, f).Width);
        }

        static int MeasureInk(Graphics g, ViewState st, string s)
        {
            int width;
            lock (st.InkWidths)
            {
                if (st.InkWidths.TryGetValue(s, out width)) return width;
            }
            int measured = TextWidth(g, s, st.Font, st.TextHFont);
            lock (st.InkWidths)
            {
                if (st.InkWidths.Count < 1024) st.InkWidths[s] = measured;
            }
            return measured;
        }

        static bool FindThenTarget(FrameGlyphs glyphs, int startRowY, int ifX, out int targetRowY, out int targetRight)
        {
            targetRowY = -1;
            targetRight = -1;
            for (int ri = 0; ri < glyphs.Rows.Count; ri++)
            {
                RowInfo row = glyphs.Rows[ri];
                if (row.Y < startRowY - 1) continue;
                int searchFrom = row.Text.Length;
                if (Math.Abs(row.Y - startRowY) <= 1)
                {
                    for (int i = 0; i < row.Glyphs.Count; i++)
                    {
                        if (row.Glyphs[i].Pos.X > ifX) { searchFrom = row.Starts[i]; break; }
                    }
                }
                int at = row.Text.IndexOf("THEN", searchFrom, StringComparison.Ordinal);
                if (at < 0) continue;
                int tokenIndex = row.FindTokenAt(at + 3);
                if (tokenIndex < 0) continue;
                targetRowY = row.Y;
                if (tokenIndex + 1 < row.Glyphs.Count)
                    targetRight = row.Glyphs[tokenIndex + 1].Pos.X;
                else
                    targetRight = row.Glyphs[tokenIndex].Pos.X + 45;
                return true;
            }
            return false;
        }

        public static List<SpanInfo> BuildSpans(VisualContext ctx, Graphics g, IEnumerable normalBuffers, IEnumerable selectedBuffers, ViewState st)
        {
            List<SpanInfo> result = st.BuildResult;
            result.Clear();
            int spanCursor = 0;
            List<SpanInfo> spanPool = st.CurrentPool == 0 ? st.SpanPool1 : st.SpanPool0;
            st.BuildPool = st.CurrentPool == 0 ? 1 : 0;
            st.BuildFailures = 0;
            st.BuildMonitorable = 0;
            st.BuildAnchorFailures = 0;
            st.FailureDetails = "";
            if (ctx == null || ctx.DebugManager == null || ctx.Handler == null) return result;

#if PERF
            long aSec = Perf.Alloc();
#endif
            int tokenCount;
            long glyphInputSig = FrameGlyphs.ComputeInputSignature(normalBuffers, selectedBuffers, out tokenCount);
            FrameGlyphs glyphs;
            if (st.Glyphs != null && st.GlyphInputSig == glyphInputSig)
            {
                glyphs = st.Glyphs;
            }
            else
            {
                glyphs = FrameGlyphs.Build(normalBuffers, selectedBuffers);
                st.Glyphs = glyphs;
                st.GlyphInputSig = glyphInputSig;
            }
            glyphs.TokenCount = tokenCount;
            foreach (RowInfo r in glyphs.Rows) r.ResetUsed();
#if PERF
            Perf.Tokens = tokenCount;
#endif
            if (st.EdgeSignature != glyphs.Signature)
            {
                st.EdgeSignature = glyphs.Signature;
                st.EdgeCache.Clear();
            }
#if PERF
            Perf.A_Glyph = Perf.Alloc() - aSec;
            aSec = Perf.Alloc();
#endif
            List<object> items = CollectDetailItems(ctx, st);
#if PERF
            Perf.A_Detail = Perf.Alloc() - aSec;
            aSec = Perf.Alloc();
            Perf.Items = items.Count;
            Perf.A_Resolve = 0;
            Perf.A_Edge = 0;
            Perf.A_Match = 0;
            Perf.A_Measure = 0;
            Perf.A_Span = 0;
            Perf.A_Type = Perf.A_Node = Perf.A_Text = Perf.A_Valid = Perf.A_Out = Perf.A_Uid = 0;
#endif
            foreach (object item in items)
            {
                try
                {
                    if (item == null) continue;
#if PERF
                    long aPart = Perf.Alloc();
#endif
                    string itemType = item.GetType().Name;
#if PERF
                    Perf.A_Type += Perf.Alloc() - aPart;
                    aPart = Perf.Alloc();
#endif
                    object node = NativeReflection.Prop(item, "Node");
#if PERF
                    Perf.A_Node += Perf.Alloc() - aPart;
                    aPart = Perf.Alloc();
#endif
                    if (node == null) continue;
                    string source;
                    if (!NativeReflection.PropString(node, "Text", out source)) source = NativeReflection.Prop(node, "Text") as string;
#if PERF
                    Perf.A_Text += Perf.Alloc() - aPart;
                    aPart = Perf.Alloc();
#endif
                    if (string.IsNullOrEmpty(source)) continue;

                    bool valid;
                    if (!NativeReflection.PropBool(item, "IsDebugValueValid", out valid)) valid = false;
#if PERF
                    Perf.A_Valid += Perf.Alloc() - aPart;
                    aPart = Perf.Alloc();
#endif
                    int itemUid = -1;
                    if (!NativeReflection.PropInt(item, "DebugInfoUId", out itemUid)) itemUid = -1;
#if PERF
                    Perf.A_Uid += Perf.Alloc() - aPart;
#endif
                    string value, kind;
#if PERF
                    long aItem = Perf.Alloc();
#endif
                    bool resolved = ResolveDisplayValue(ctx, st, item, itemUid, valid, out value, out kind);
#if PERF
                    Perf.A_Resolve += Perf.Alloc() - aItem;
#endif
                    if (!resolved) continue;

                    int len;
                    if (!NativeReflection.PropInt(node, "TextLength", out len)) len = 0;
                    ViewState.EdgeEntry edgeEntry;
                    Point end;
                    if (st.EdgeCache.TryGetValue(node, out edgeEntry) && edgeEntry.Length == len
                        && string.Equals(edgeEntry.Text, source, StringComparison.Ordinal))
                    {
                        end = edgeEntry.Edge;
                    }
                    else
                    {
#if PERF
                        aItem = Perf.Alloc();
#endif
                        end = ctx.Edge(node, len, "Right", "Visible");
                        if (end != Point.Empty && st.EdgeCache.Count < 4096)
                        {
                            ViewState.EdgeEntry created = new ViewState.EdgeEntry();
                            created.Length = len;
                            created.Text = source;
                            created.Edge = end;
                            st.EdgeCache[node] = created;
                        }
                    }
#if PERF
                    Perf.A_Edge += Perf.Alloc() - aItem;
#endif
                    if (end == Point.Empty)
                    {
                        st.BuildFailures++;
                        AddFailure(st, "native-edge uid=" + itemUid + " type=" + itemType);
                        continue;
                    }
                    st.BuildMonitorable++;

                    // GetDebugNodes/GetDebugDetailNodes also return items on
                    // lines just outside the painted viewport.  They have no
                    // glyphs in this frame, so they are not anchor failures.
#if PERF
                    long aPhase = Perf.Alloc();
#endif
                    RowInfo row = glyphs.FindRow(end.Y);
                    if (row == null) continue;

                    int firstToken, lastToken;
                    if (!row.TryMatch(source, out firstToken, out lastToken))
                    {
                        st.BuildAnchorFailures++;
                        st.BuildFailures++;
                        if (st.BuildAnchorFailures <= 8 && st.Spans.Count == 0)
                            Log.Write("NO_ANCHOR uid=" + itemUid + " type=" + itemType + " text=" + source + " row=" + end.Y + " glyphs=" + row.Glyphs.Count);
                        AddFailure(st, "anchor uid=" + itemUid + " type=" + itemType + " text=" + source + " row=" + end.Y);
                        continue;
                    }

                    GlyphInfo anchorGlyph = row.Glyphs[firstToken];
                    GlyphInfo lastGlyph = row.Glyphs[lastToken];
                    Point ap = anchorGlyph.Pos;
                    Point lastPos = lastGlyph.Pos;
                    int right = -1;
                    for (int i = lastToken + 1; i < row.Glyphs.Count; i++)
                    {
                        Point p = row.Glyphs[i].Pos;
                        if (p.X > lastPos.X) { right = p.X; break; }
                    }
                    if (right < 0) right = ap.X + (int)Math.Ceiling(g.MeasureString(source, st.Font).Width);
                    bool statement = itemType == "SCLDebugItemStatement" || node.GetType().Name.StartsWith("SCLStatement", StringComparison.Ordinal);
                    if (statement)
                    {
                        string stText = (NativeReflection.Prop(node, "Text") as string ?? "").Trim();
                        if (!string.Equals(stText, "IF", StringComparison.OrdinalIgnoreCase)) continue;
                        int thenY, thenRight;
                        if (!FindThenTarget(glyphs, ap.Y, ap.X, out thenY, out thenRight)) continue;
                        ap = new Point(ap.X, thenY);
                        right = thenRight;
                    }
#if PERF
                    Perf.A_Match += Perf.Alloc() - aPhase;
                    aPhase = Perf.Alloc();
#endif

                    string label = ValueFormat.WidthReference(kind, value);
                    int ink = Math.Max(MeasureInk(g, st, value), MeasureInk(g, st, label));
                    int pad = Math.Max(2, (int)Math.Round(st.LinePx * 0.15f));
                    int slotW = ink + 2 * pad + 2;
                    int gap = Math.Max(3, st.LinePx / 5);
#if PERF
                    Perf.A_Measure += Perf.Alloc() - aPhase;
                    aPhase = Perf.Alloc();
#endif

                    SpanInfo s;
                    if (spanCursor < spanPool.Count) s = spanPool[spanCursor];
                    else { s = new SpanInfo(); spanPool.Add(s); }
                    spanCursor++;
                    s.EndX = right;
                    s.RowY = ap.Y;
                    s.Uid = itemUid;
                    s.Value = value;
                    s.Kind = kind;
                    s.Text = source;
                    s.Raw = value;
                    s.DebugItem = item;
                    s.RowHeight = st.LinePx;
                    s.Width = slotW;
                    s.Advance = slotW + 2 * gap;
                    result.Add(s);
#if PERF
                    Perf.A_Span += Perf.Alloc() - aPhase;
#endif
                }
                catch (Exception ex) { Log.Error("layout-item", ex); }
            }
#if PERF
            long aSort = Perf.Alloc();
#endif
            result.Sort(delegate(SpanInfo a, SpanInfo b)
            {
                int c = a.RowY.CompareTo(b.RowY);
                return c != 0 ? c : a.EndX.CompareTo(b.EndX);
            });
#if PERF
            Perf.A_Sort = Perf.Alloc() - aSort;
            Perf.A_Items = Perf.Alloc() - aSec;
            Perf.Spans = result.Count;
#endif
            return result;
        }

        static void AddFailure(ViewState st, string detail)
        {
            if (st.FailureDetails.Length < 1400)
                st.FailureDetails += (st.FailureDetails.Length == 0 ? "" : " | ") + detail;
        }
    }
}
