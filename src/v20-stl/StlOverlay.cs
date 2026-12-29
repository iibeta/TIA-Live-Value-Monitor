using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using HarmonyLib;

namespace TiaStMonitor.V20
{
    internal static class StlSession
    {
        public const string PatchId = "tia-st-monitor.editor.v20.stl";
        public const string Version = "stl-v20-port-71-adaptive-width-all";
        public static volatile bool Enabled;
        public static string StateDir = "";
    }

    /// <summary>
    /// STL-only injection entry. This DLL does not reference or patch any SCL
    /// TextEditor type; it only patches StatementTextEditor.STXView.
    /// </summary>
    public static class StlEntry
    {
        static Harmony harmony;

        public static int Entry(string arg)
        {
            try
            {
                string dir = Path.GetFullPath(arg);
                Directory.CreateDirectory(dir);
                StlSession.StateDir = dir;
                Log.Init(dir, "editor-v20-stl.log");
                StlSession.Enabled = File.Exists(Path.Combine(dir, "stl-enabled.flag"));
                Log.Write("STL_START pid=" + System.Diagnostics.Process.GetCurrentProcess().Id
                    + " version=" + StlSession.Version + " enabled=" + (StlSession.Enabled ? "true" : "false"));

                Assembly asm = FindAssembly("Siemens.Simatic.Lang.StatementTextEditor");
                if (asm == null)
                {
                    string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                        "Siemens.Simatic.Lang.StatementTextEditor.dll");
                    if (File.Exists(path)) asm = Assembly.LoadFrom(path);
                }
                if (asm == null) throw new InvalidOperationException("StatementTextEditor assembly not loaded");

                Type viewType = asm.GetType("Siemens.Simatic.PlcLanguages.StatementTextEditor.View.STXView", true);
                Type childrenManagerType = asm.GetType(
                    "Siemens.Simatic.PlcLanguages.StatementTextEditor.View.STXViewChildrenManager", true);
                MethodInfo childrenPaint = childrenManagerType.GetMethod("OnPaint",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new Type[] { typeof(PaintEventArgs) }, null);
                if (childrenPaint == null)
                    throw new MissingMethodException("STXViewChildrenManager.OnPaint(PaintEventArgs)");

                try { new Harmony(StlSession.PatchId).UnpatchAll(StlSession.PatchId); } catch { }
                harmony = new Harmony(StlSession.PatchId);
                MethodInfo prefix = typeof(StlOverlay).GetMethod("OnChildrenPaintPrefix",
                    BindingFlags.Static | BindingFlags.NonPublic);
                harmony.Patch(childrenPaint, prefix: new HarmonyMethod(prefix));
                Log.Write("STL_PATCHED view=" + viewType.FullName
                    + " method=" + childrenManagerType.Name + "." + childrenPaint.Name
                    + " mode=prefix-zorder");
                // Route hover over our "变量信息" box into TIA's own tooltip pipeline:
                // 1) UpdateHoverObjects postfix points HoverLine/HoverSegment at the
                //    native variable segment of that line.
                // 2) GetRectFromHoverObjects postfix keeps the tooltip hot area on
                //    our painted box (so the native 500 ms timer sees the pointer).
                try
                {
                    MethodInfo updateHover = viewType.GetMethod("UpdateHoverObjects",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                        new Type[] { typeof(Point) }, null);
                    Type extType = asm.GetType(
                        "Siemens.Simatic.PlcLanguages.StatementTextEditor.View.STXToolTipExtender", false);
                    MethodInfo getRect = extType == null ? null : extType.GetMethod("GetRectFromHoverObjects",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                        Type.EmptyTypes, null);
                    if (updateHover != null)
                        harmony.Patch(updateHover, postfix: new HarmonyMethod(typeof(StlOverlay).GetMethod(
                            "OnUpdateHoverPostfix", BindingFlags.Static | BindingFlags.NonPublic)));
                    if (getRect != null)
                        harmony.Patch(getRect, postfix: new HarmonyMethod(typeof(StlOverlay).GetMethod(
                            "OnGetTooltipRectPostfix", BindingFlags.Static | BindingFlags.NonPublic)));
                    Log.Write("STL_PATCHED_HOVER update=" + (updateHover != null)
                        + " rect=" + (getRect != null) + " extender=" + (extType != null));
                }
                catch (Exception ex) { Log.Error("stl-hover-patch", ex); }
                OfflineGate.EnsurePatched();
                MonitorHub.RegisterStl(typeof(StlEntry).Assembly);
                MonitorHub.RequestTakeover();
                DispatchToolbar(true);
                return 0;
            }
            catch (Exception ex)
            {
                Log.Error("stl-entry", ex);
                try { new Harmony(StlSession.PatchId).UnpatchAll(StlSession.PatchId); } catch { }
                return 1;
            }
        }

        public static int Rollback(string arg)
        {
            try
            {
                try { new Harmony(StlSession.PatchId).UnpatchAll(StlSession.PatchId); } catch { }
                StlSession.Enabled = false;
                DispatchToolbar(false);
                MonitorHub.ClearStl(typeof(StlEntry).Assembly);
                Log.Write("STL_ROLLBACK");
                return 0;
            }
            catch (Exception ex)
            {
                Log.Error("stl-rollback", ex);
                return 1;
            }
        }

        static Assembly FindAssembly(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == name) return a;
            return null;
        }

        static void DispatchToolbar(bool attach)
        {
            try
            {
                Control ui = Control.FromHandle(Process.GetCurrentProcess().MainWindowHandle);
                if (ui == null) { Log.Write("STL_TOOLBAR_UI_UNAVAILABLE"); return; }
                System.Windows.Forms.MethodInvoker action = attach
                    ? new System.Windows.Forms.MethodInvoker(ToolbarButton.Attach)
                    : new System.Windows.Forms.MethodInvoker(ToolbarButton.Detach);
                if (ui.InvokeRequired) ui.BeginInvoke(action);
                else action();
            }
            catch (Exception ex) { Log.Error("stl-toolbar-dispatch", ex); }
        }

    }

    internal static class StlOverlay
    {
        sealed class StlRefComparer : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b) { return object.ReferenceEquals(a, b); }
            public int GetHashCode(object o) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o); }
        }
        static readonly Dictionary<object, bool> LoggedViews = new Dictionary<object, bool>(new StlRefComparer());
        static readonly Dictionary<object, bool> LoggedLiveViews = new Dictionary<object, bool>(new StlRefComparer());
        static readonly Dictionary<object, List<HoverTarget>> HoverByView = new Dictionary<object, List<HoverTarget>>(new StlRefComparer());
        static readonly Dictionary<object, bool> PaintedViews = new Dictionary<object, bool>(new StlRefComparer());
        static readonly Dictionary<object, Point> LastHoverPoints = new Dictionary<object, Point>(new StlRefComparer());
        static readonly object LastHoverGate = new object();
        static readonly Dictionary<object, bool> ViewVisibility = new Dictionary<object, bool>(new StlRefComparer());
        sealed class WidthState
        {
            public readonly Dictionary<string, int> Values =
                new Dictionary<string, int>(StringComparer.Ordinal);
        }
        static readonly object WidthGate = new object();
        static ConditionalWeakTable<object, WidthState> WidthStates =
            new ConditionalWeakTable<object, WidthState>();
        static int VisibilityLogs;
        static int NativeTipLogs;
        static int ColLogs;
        static int AddressLogs;
        static readonly Dictionary<int, Font> Fonts = new Dictionary<int, Font>();
        static MethodInfo getLineMethod;
        static MethodInfo getSegmentMethod;
        static MethodInfo getIdentifierMethod;
        static MethodInfo getDisplayStringMethod;
        static MethodInfo getLineCommentMethod;
        static Type requestIndexEnum;
        static readonly SolidBrush AmberWash = new SolidBrush(Color.FromArgb(255, 200, 100));
        static readonly SolidBrush GreenWash = new SolidBrush(Color.FromArgb(198, 255, 214));
        static readonly SolidBrush PurpleWash = new SolidBrush(Color.FromArgb(218, 198, 255));
        static readonly SolidBrush NeutralFill = new SolidBrush(Color.White);
        static readonly SolidBrush CommentFill = new SolidBrush(Color.FromArgb(240, 240, 240));
        static readonly Pen NeutralBorder = new Pen(Color.FromArgb(200, 200, 200), 1f);
        static readonly SolidBrush InkBlack = new SolidBrush(Color.Black);
        static readonly StringFormat CenterFormat = CreateCenterFormat();
        static readonly StringFormat LeftFormat = CreateLeftFormat();

        sealed class StlBox
        {
            public RectangleF Rect;
            public string Text;
            public bool TrueValue;
            public int Kind; // 0=RLO, 1=值, 2=额外, 3=变量名
            public int FontPx;
        }

        // Between frames only geometry and native references are retained for
        // tooltip hit-testing.  Live values and comment text are never cached;
        // they are read again from TIA on every paint.
        sealed class HoverTarget
        {
            public RectangleF Rect;
            public object NativeLine;
            public object NativeSegment;
            public int NativePointX;
        }

        static StringFormat CreateCenterFormat()
        {
            StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone();
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Center;
            sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
            sf.Trimming = StringTrimming.None;
            return sf;
        }

        static StringFormat CreateLeftFormat()
        {
            StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone();
            sf.Alignment = StringAlignment.Near;
            sf.LineAlignment = StringAlignment.Center;
            sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
            sf.Trimming = StringTrimming.None;
            return sf;
        }

        static Dictionary<string, int> WidthsFor(object view)
        {
            lock (WidthGate)
            {
                return WidthStates.GetValue(view, delegate { return new WidthState(); }).Values;
            }
        }

        // Called when the shared monitor switch turns monitoring off (or a new
        // injection replaces this one), so a later monitor-on session starts
        // from fresh compact widths instead of remembering a previous run.
        public static void ResetWidths()
        {
            lock (WidthGate)
            {
                WidthStates = new ConditionalWeakTable<object, WidthState>();
            }
        }

        // Repaint every STL view that has previously drawn an overlay, so
        // toggling from the shared toolbar overflow menu clears/restores the
        // boxes immediately (the overflow click does not focus the editor).
        public static void RepaintAll()
        {
            List<object> views;
            lock (PaintedViews) views = new List<object>(PaintedViews.Keys);
            foreach (object view in views) NativeReflection.RepaintView(view);
        }

        public static void ClearBoxes()
        {
            lock (HoverByView) HoverByView.Clear();
            lock (LastHoverGate) LastHoverPoints.Clear();
        }

        static void ClearHover(object view)
        {
            if (view == null) return;
            lock (HoverByView) HoverByView.Remove(view);
            lock (LastHoverGate) LastHoverPoints.Remove(view);
        }

        // Prefix on STXViewChildrenManager.OnPaint.  STXView.Redraw has
        // already painted background, program text, border and caret; the
        // native child overlays (starting with DebugOverlay, the monitoring
        // panel) are painted after this prefix.  Our boxes therefore sit
        // above the program text but below every native overlay, matching
        // SCL's ContentDraw -> Postdraw ordering.
        static void OnChildrenPaintPrefix(object __instance, PaintEventArgs e)
        {
            if (__instance == null || e == null || e.Graphics == null) return;
            object context = NativeReflection.Field(__instance, "m_Context");
            object view = context == null ? null : NativeReflection.Field(context, "m_View");
            if (view == null) return;
            lock (PaintedViews) PaintedViews[view] = true;
            if (!StlSession.Enabled) { ClearHover(view); return; }
            // A block can mix languages network by network (LAD + SCL + STL).
            // STXView is itself the STL network view, so gate on this view's
            // own visibility instead of the block's first network language.
            if (!NativeReflection.IsViewVisible(view))
            {
                ClearHover(view);
                NoteVisibility(view, false);
                return;
            }
            NoteVisibility(view, true);
            try
            {
                if (MonitorHub.IsTiaOffline())
                {
                    ClearHover(view);
                    return;
                }
                object debugMode = NativeReflection.Field(view, "m_DebugMode");
                if (!(debugMode is bool) || !(bool)debugMode) { ClearHover(view); return; }
                object dm = NativeReflection.Field(view, "m_DebugManager");
                if (dm == null) { ClearHover(view); return; }

                object cm = NativeReflection.Field(view, "m_ContentManager");
                if (cm == null) { ClearHover(view); return; }
                object factory = NativeReflection.Prop(cm, "LineFactory");
                if (factory == null) { ClearHover(view); return; }
                int count = ToInt(NativeReflection.Prop(factory, "Count"));
                if (count <= 0 || count > 20000) { ClearHover(view); return; }
                Dictionary<string, int> widths = WidthsFor(view);

                EnsureMethods(dm, factory, view);
                if (getLineMethod == null || getIdentifierMethod == null || getDisplayStringMethod == null)
                {
                    ClearHover(view);
                    return;
                }
                if (ColLogs == 0 && requestIndexEnum != null)
                {
                    ColLogs++;
                    string enumNames = "";
                    try { enumNames = string.Join(",", Enum.GetNames(requestIndexEnum)); } catch { }
                    Log.Write("STL_ENUM type=" + requestIndexEnum.FullName + " names=" + enumNames);
                }

                int viewH = ToInt(NativeReflection.Prop(view, "Height"));
                int viewW = ToInt(NativeReflection.Prop(view, "Width"));
                if (viewH <= 0 || viewW <= 0) { ClearHover(view); return; }
                int leftBorder = ToInt(NativeReflection.Field(view, "m_LeftBorder"));
                int topBorder = ToInt(NativeReflection.Field(view, "m_TopBorder"));
                bool firstLog;
                lock (LoggedViews) { firstLog = !LoggedViews.ContainsKey(view); }
                if (firstLog) { lock (LoggedViews) { LoggedViews[view] = true; } }
                bool firstLiveLog = false;
                if (!firstLog)
                {
                    lock (LoggedLiveViews)
                    {
                        firstLiveLog = !LoggedLiveViews.ContainsKey(view);
                        if (firstLiveLog) LoggedLiveViews[view] = true;
                    }
                }

                GraphicsState clipState = e.Graphics.Save();
                try
                {
                // "程序段范围" is this STXView's visible editor viewport.
                // The monitoring panel is not the clip boundary: native
                // children cover us later by paint order.
                e.Graphics.SetClip(new Rectangle(0, 0, viewW, viewH), CombineMode.Intersect);
                List<StlBox> boxes = new List<StlBox>();
                List<HoverTarget> hovers = new List<HoverTarget>();
                List<string> samples = new List<string>();
                for (int i = 0; i < count; i++)
                {
                    object line = null;
                    try { line = getLineMethod.Invoke(factory, new object[] { i }); } catch { }
                    if (line == null) continue;
                    int lineY = ToInt(NativeReflection.Prop(line, "LocationY"));
                    int lineH = ToInt(NativeReflection.Prop(line, "Height"));
                    int screenY = lineY + topBorder;
                    if (screenY + lineH < 0 || screenY > viewH) continue;

                    int segCount = ToInt(NativeReflection.Prop(line, "Count"));
                    if (segCount <= 0) continue;
                    int maxX = 0;
                    string lineText = "";
                    for (int s = 0; s < segCount; s++)
                    {
                        object seg = null;
                        try { seg = getSegmentMethod.Invoke(line, new object[] { s }); } catch { }
                        if (seg == null) continue;
                        int sx = ToInt(NativeReflection.Prop(seg, "LocationX"));
                        int sw = ToInt(NativeReflection.Prop(seg, "Width"));
                        int right = sx + sw;
                        if (right > maxX) maxX = right;
                        string st = NativeReflection.Prop(seg, "Text") as string;
                        if (!string.IsNullOrEmpty(st)) lineText += st;
                    }
                    if (maxX <= 0 || string.IsNullOrEmpty(lineText)) continue;

                    object id = null;
                    try { id = getIdentifierMethod.Invoke(null, new object[] { line }); } catch { }
                    if (id == null) continue;

                    string colRlo = null;
                    string colValue = null;
                    string colExtra = null;
                    bool rloTrue = false;
                    bool valueTrue = false;
                    string allValues = "";
                    for (int k = 0; k < 3; k++)
                    {
                        object req = Enum.ToObject(requestIndexEnum, k);
                        object[] args = new object[] { id, req, false, false };
                        object res = null;
                        try { res = getDisplayStringMethod.Invoke(dm, args); } catch { }
                        string value = res as string;
                        if (string.IsNullOrEmpty(value) || value == "-") continue;
                        bool bt = args[2] is bool && (bool)args[2];
                        bool outdated = args[3] is bool && (bool)args[3];
                        if (allValues.Length > 0) allValues += " | ";
                        allValues += value + (outdated ? "(old)" : "");
                        if (k == 0 && colRlo == null) { colRlo = value; rloTrue = bt; }
                        else if (k == 1 && colValue == null) { colValue = value; valueTrue = bt; }
                        else if (k == 2 && colExtra == null) { colExtra = value; }
                    }
                    // Temporary diagnostic: enumerate every native AwlRequestIndex
                    // column for CALL parameter / first rows so the address
                    // column can be read from TIA directly instead of parsing
                    // source text.
                    bool colDiagLine = i < 4
                        || lineText.IndexOf("CALL", StringComparison.OrdinalIgnoreCase) >= 0
                        || lineText.IndexOf("IN :=", StringComparison.OrdinalIgnoreCase) >= 0
                        || lineText.IndexOf("PT :=", StringComparison.OrdinalIgnoreCase) >= 0
                        || lineText.IndexOf("Q :=", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (ColLogs < 140 && colDiagLine)
                    {
                        for (int dk = 0; dk < 18 && ColLogs < 140; dk++)
                        {
                            try
                            {
                                object dreq = Enum.ToObject(requestIndexEnum, dk);
                                string dname = Enum.GetName(requestIndexEnum, dreq) ?? ("#" + dk);
                                object dres = getDisplayStringMethod.Invoke(dm, new object[] { id, dreq, false, false });
                                string dval = dres as string;
                                if (!string.IsNullOrEmpty(dval))
                                {
                                    ColLogs++;
                                    Log.Write("STL_COL line=" + i + " k=" + dk + " name=" + dname
                                        + " val=[" + Trim(dval, 80) + "]");
                                }
                            }
                            catch { }
                        }
                    }
                    if ((firstLog || firstLiveLog) && samples.Count < 40)
                        samples.Add(i + ":[" + Trim(lineText, 40) + "]=(" + allValues + ")");
                    // Keep a small vertical gap between adjacent program
                    // lines.  Using the full line height makes neighbouring
                    // rows touch each other and look overlapped.
                    int boxH = Math.Max(12, lineH - 2);
                    // The gray variable-info boxes keep a little extra
                    // vertical breathing room and stay centered in the row;
                    // their fill/border otherwise reads as touching the
                    // neighbouring line.
                    int commentBoxH = Math.Max(12, boxH - 2);
                    int commentY = screenY + Math.Max(0, (boxH - commentBoxH) / 2);
                    float fs = Math.Max(10f, Math.Min(13f, lineH * 0.56f));
                    Font font = GetFont((int)Math.Round(fs));
                    int gapPx = (int)Math.Ceiling(e.Graphics.MeasureString("  ", font, 1000, CenterFormat).Width);
                    if (gapPx < 5) gapPx = 5;
                    int firstGapPx = (int)Math.Ceiling(e.Graphics.MeasureString("      ", font, 1000, CenterFormat).Width);
                    if (firstGapPx < 18) firstGapPx = 18;
                    int nextX = leftBorder + maxX + firstGapPx;
                    bool longCommentTest = !string.IsNullOrEmpty(StlSession.StateDir)
                        && File.Exists(Path.Combine(StlSession.StateDir, "long-comment-test.flag"));
                    string lineComment = GetNativeLineComment(view, line);
                    if (string.IsNullOrWhiteSpace(lineComment))
                        lineComment = GetNativeLineString(line, "GetAdditionalComment");
                    if (string.IsNullOrWhiteSpace(lineComment))
                        lineComment = GetNativeLineString(line, "GetHierarchicalComment");
                    if (!string.IsNullOrWhiteSpace(lineComment))
                        lineComment = lineComment.Replace("\r", " ").Replace("\n", " ").Trim();
                    string varNameForTip = ExtractVariableName(lineText);
                    object tipSeg = null;
                    int tipPx = 0;
                    FindNativeVariableSegment(line, varNameForTip, leftBorder, out tipSeg, out tipPx);
                    // User-requested order: RLO, value, extra, address, variable info.
                    // Missing fields are not added, so later boxes move left.
                    if (colRlo != null)
                    {
                        bool rloOn = rloTrue || string.Equals(colRlo.Trim(), "1", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(colRlo.Trim(), "TRUE", StringComparison.OrdinalIgnoreCase);
                        AddBox(boxes, e.Graphics, font, boxH, screenY, ref nextX,
                            "RLO: " + Shorten(colRlo, 12), rloOn, 0, "rlo|" + i, widths);
                    }
                    if (colValue != null)
                    {
                        string kind = "";
                        try { kind = InferKind(lineText, colValue); } catch { }
                        string kindKey = ValueFormat.KindKey(kind);
                        int inlineLimit = (kindKey == "string" || kindKey == "wstring") ? 30 : 36;
                        string valueText = "值: " + Shorten(colValue, inlineLimit);
                        string valueKey = i + "|" + (kind ?? "") + "|" + lineText;
                        AddBox(boxes, e.Graphics, font, boxH, screenY, ref nextX,
                            valueText, valueTrue, 1, valueKey, widths);
                    }
                    if (colExtra != null)
                    {
                        AddBox(boxes, e.Graphics, font, boxH, screenY, ref nextX,
                            "额外: " + Shorten(colExtra, 46), false, 2, "extra|" + i, widths);
                    }
                    // The absolute address comes from TIA's own line model
                    // (the data behind the native "地址" column), never from
                    // parsing the editor's source text.
                    string address = GetNativeLineString(line, "GetAdditionalAbsoluteInformation");
                    if (address != null)
                    {
                        address = address.Replace("\r", " ").Replace("\n", " ").Trim();
                        if (address.Length == 0) address = null;
                    }
                    if (address != null)
                    {
                        if (AddressLogs < 60)
                        {
                            AddressLogs++;
                            Log.Write("STL_ADDR line=" + i + " val=[" + Trim(address, 80) + "]");
                        }
                        string addrText = "地址: " + Shorten(address, 24);
                        if (longCommentTest)
                            addrText += "（地址中文备注：测试长中文备注显示效果）";
                        AddBox(boxes, e.Graphics, font, boxH, screenY, ref nextX,
                            Shorten(addrText, 60), false, 4, "addr|" + i, widths);
                    }
                    if (!string.IsNullOrWhiteSpace(lineComment))
                    {
                        StlBox cb = AddBox(boxes, e.Graphics, font, commentBoxH, commentY, ref nextX,
                            "变量信息: " + lineComment, false, 3);
                        AttachNativeHover(hovers, cb, line, tipSeg, tipPx, viewW, viewH);
                    }
                    if (longCommentTest && varNameForTip != null)
                    {
                        string varText = "变量信息: " + Shorten(varNameForTip, 16)
                            + " 中文备注：这是一个很长的变量说明用于测试显示效果";
                        StlBox cb = AddBox(boxes, e.Graphics, font, commentBoxH, commentY, ref nextX,
                            varText, false, 3);
                        AttachNativeHover(hovers, cb, line, tipSeg, tipPx, viewW, viewH);
                    }
                }
                if (firstLog)
                {
                    string sample = "";
                    for (int i = 0; i < samples.Count; i++) { if (i > 0) sample += " ; "; sample += samples[i]; }
                    Log.Write("STL_VIEW lines=" + count + " boxes=" + boxes.Count
                        + " viewW=" + viewW + " viewH=" + viewH
                        + " sample=" + sample);
                }
                else if (firstLiveLog && boxes.Count > 0)
                {
                    string liveSample = "";
                    for (int i = 0; i < samples.Count; i++) { if (i > 0) liveSample += " ; "; liveSample += samples[i]; }
                    Log.Write("STL_LIVE lines=" + count + " boxes=" + boxes.Count + " sample=" + liveSample);
                }
                lock (HoverByView)
                {
                    if (hovers.Count > 0) HoverByView[view] = hovers;
                    else HoverByView.Remove(view);
                }
                if (hovers.Count == 0) lock (LastHoverGate) LastHoverPoints.Remove(view);
                if (boxes.Count == 0) return;
                PaintBoxes(e.Graphics, boxes);
                }
                finally { try { e.Graphics.Restore(clipState); } catch { } }
            }
            catch (Exception ex) { Log.Error("stl-children-paint", ex); }
        }

        static void PaintBoxes(Graphics g, List<StlBox> boxes)
        {
            GraphicsState state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                foreach (StlBox b in boxes)
                {
                    if (string.IsNullOrEmpty(b.Text)) continue;
                    float radius = Math.Min(2.5f, b.Rect.Height / 4f);
                    using (GraphicsPath path = RoundedRect(b.Rect, radius))
                    {
                        SolidBrush brush;
                        if (b.Kind == 0) brush = b.TrueValue ? GreenWash : PurpleWash;
                        else if (b.Kind == 1) brush = AmberWash;
                        else if (b.Kind == 3) brush = CommentFill;
                        else brush = NeutralFill;
                        g.FillPath(brush, path);
                        if (b.Kind >= 2)
                            g.DrawPath(NeutralBorder, path);
                        RectangleF textRect = new RectangleF(b.Rect.X + 2f, b.Rect.Y,
                            Math.Max(1f, b.Rect.Width - 4f), b.Rect.Height);
                        Rectangle drawRect = Rectangle.Round(b.Rect);
                        drawRect.X += 4;
                        drawRect.Width -= 8;
                        g.DrawString(b.Text, GetFont(b.FontPx), InkBlack, drawRect, LeftFormat);
                    }
                }
            }
            finally { try { g.Restore(state); } catch { } }
        }

        static void EnsureMethods(object dm, object factory, object view)
        {
            if (getLineMethod == null)
            {
                getLineMethod = factory.GetType().GetMethod("GetDisplayLine",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new Type[] { typeof(int) }, null);
            }
            if (getSegmentMethod == null)
            {
                Type lineType = getLineMethod == null ? null : getLineMethod.ReturnType;
                if (lineType != null)
                    getSegmentMethod = lineType.GetMethod("GetSegment",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                        new Type[] { typeof(int) }, null);
            }
            if (getIdentifierMethod == null)
            {
                Type dv = dm.GetType().Assembly.GetType(
                    "Siemens.Simatic.PlcLanguages.StatementTextEditor.Controller.DebugSupport.DebugValueStorage");
                if (dv != null)
                    getIdentifierMethod = dv.GetMethod("GetDebugValueIdentifier",
                        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            }
            if (getDisplayStringMethod == null)
            {
                getDisplayStringMethod = dm.GetType().GetMethod("GetDebugDisplayString",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (getDisplayStringMethod != null)
                {
                    ParameterInfo[] ps = getDisplayStringMethod.GetParameters();
                    if (ps.Length > 1) requestIndexEnum = ps[1].ParameterType;
                }
            }
            if (getLineCommentMethod == null)
            {
                Type tagInfoType = view.GetType().Assembly.GetType(
                    "Siemens.Simatic.PlcLanguages.StatementTextEditor.View.STXViewTagInfo");
                if (tagInfoType != null)
                    getLineCommentMethod = tagInfoType.GetMethod("GetLineComment",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            }
        }

        static string GetNativeLineComment(object view, object line)
        {
            if (view == null || line == null || getLineCommentMethod == null) return null;
            try
            {
                object tagInfo = NativeReflection.Field(view, "m_STXViewTagInfo");
                if (tagInfo == null) tagInfo = NativeReflection.Prop(view, "STXViewTagInfo");
                if (tagInfo == null) return null;
                return getLineCommentMethod.Invoke(tagInfo, new object[] { line }) as string;
            }
            catch { return null; }
        }

        static string GetNativeLineString(object line, string methodName)
        {
            if (line == null) return null;
            try
            {
                object result = NativeReflection.Call(line, methodName);
                return result as string;
            }
            catch { return null; }
        }

        static Font GetFont(int px)
        {
            if (px < 6) px = 6;
            if (px > 24) px = 24;
            lock (Fonts)
            {
                Font f;
                if (!Fonts.TryGetValue(px, out f))
                {
                    f = new Font("Microsoft YaHei UI", px, FontStyle.Regular, GraphicsUnit.Pixel);
                    Fonts[px] = f;
                }
                return f;
            }
        }

        static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            GraphicsPath p = new GraphicsPath();
            if (d <= 0.1f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static StlBox AddBox(List<StlBox> boxes, Graphics g, Font font, int boxH,
            int screenY, ref int nextX, string text, bool trueValue, int kind,
            string widthKey = null, Dictionary<string, int> widths = null)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            float ink = g.MeasureString(text, font, 1000, CenterFormat).Width;
            // Same rule as SCL for every box, including the variable-info
            // comment box: current displayed text plus two character-widths
            // of headroom; grow-only high-water when a width lane is given.
            int baseInk = (int)Math.Ceiling(ink);
            int margin = Math.Max(2,
                (int)Math.Ceiling(g.MeasureString("00", font, 1000, CenterFormat).Width));
            int wanted = baseInk + margin;
            if (!string.IsNullOrEmpty(widthKey) && widths != null)
            {
                int high;
                widths.TryGetValue(widthKey, out high);
                if (wanted > high)
                {
                    high = wanted;
                    widths[widthKey] = high;
                }
                if (high > ink) ink = high;
            }
            else
            {
                ink = wanted;
            }
            // 自适应宽度：ink 已包含两个字符余量（高水位只增不减），
            // 只再留 2px 绘制边距，不再额外叠加固定 24px 空白。
            int boxW = (int)Math.Ceiling(ink) + 2;
            StlBox box = new StlBox();
            box.Rect = new RectangleF(nextX, screenY, boxW, boxH);
            box.Text = text;
            box.TrueValue = trueValue;
            box.Kind = kind;
            box.FontPx = (int)Math.Round(font.Size);
            boxes.Add(box);
            int gapPx = (int)Math.Ceiling(g.MeasureString("  ", font, 1000, CenterFormat).Width);
            if (gapPx < 5) gapPx = 5;
            nextX += boxW + gapPx;
            return box;
        }

        static void SetField(object target, string name, object value)
        {
            if (target == null) return;
            Type t = target.GetType();
            while (t != null)
            {
                FieldInfo f = t.GetField(name,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (f != null) { f.SetValue(target, value); return; }
                t = t.BaseType;
            }
        }

        static void AttachNativeHover(List<HoverTarget> hovers, StlBox box, object line,
            object seg, int nativePointX, int viewW, int viewH)
        {
            if (hovers == null || box == null || line == null || seg == null) return;
            RectangleF visible = RectangleF.Intersect(box.Rect,
                new RectangleF(0f, 0f, viewW, viewH));
            if (visible.Width <= 0f || visible.Height <= 0f) return;
            HoverTarget t = new HoverTarget();
            t.Rect = visible;
            t.NativeLine = line;
            t.NativeSegment = seg;
            t.NativePointX = nativePointX;
            hovers.Add(t);
        }

        static void FindNativeVariableSegment(object line, string varName, int leftBorder,
            out object segFound, out int nativePointX)
        {
            segFound = null;
            nativePointX = 0;
            if (line == null || getSegmentMethod == null) return;
            int n = ToInt(NativeReflection.Prop(line, "Count"));
            object fallback = null;
            int fallbackX = 0;
            for (int s = 0; s < n; s++)
            {
                object seg = null;
                try { seg = getSegmentMethod.Invoke(line, new object[] { s }); } catch { }
                if (seg == null) continue;
                string txt = (NativeReflection.Prop(seg, "Text") as string) ?? "";
                string tr = txt.Trim();
                if (tr.Length == 0) continue;
                int sx = ToInt(NativeReflection.Prop(seg, "LocationX"));
                int sw = ToInt(NativeReflection.Prop(seg, "Width"));
                int px = leftBorder + sx + Math.Max(1, sw) / 2;
                if (!string.IsNullOrEmpty(varName)
                    && tr.IndexOf(varName, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    segFound = seg;
                    nativePointX = px;
                    return;
                }
                if (fallback == null && (tr.IndexOf('#') >= 0 || tr.IndexOf('"') >= 0 || tr.StartsWith("%")))
                {
                    fallback = seg;
                    fallbackX = px;
                }
            }
            segFound = fallback;
            nativePointX = fallbackX;
        }

        static HoverTarget FindCommentBox(object view, Point pt)
        {
            if (view == null) return null;
            lock (HoverByView)
            {
                List<HoverTarget> hovers;
                if (!HoverByView.TryGetValue(view, out hovers) || hovers == null) return null;
                for (int i = 0; i < hovers.Count; i++)
                {
                    HoverTarget b = hovers[i];
                    if (b == null || b.NativeSegment == null) continue;
                    if (pt.X >= b.Rect.Left && pt.X < b.Rect.Right
                        && pt.Y >= b.Rect.Top && pt.Y < b.Rect.Bottom)
                        return b;
                }
            }
            return null;
        }

        // Postfix on STXView.UpdateHoverObjects(Point).  Only when the pointer is
        // over one of our comment boxes do we point the native hover state at the
        // variable segment that owns that line's native comment.  TIA's extender
        // then builds the official tooltip text from its own HoverSegment.
        static void OnUpdateHoverPostfix(object __instance, Point pt)
        {
            if (__instance == null) return;
            if (!StlSession.Enabled)
            {
                lock (LastHoverGate) LastHoverPoints.Remove(__instance);
                return;
            }
            HoverTarget hit = FindCommentBox(__instance, pt);
            if (hit == null)
            {
                lock (LastHoverGate) LastHoverPoints.Remove(__instance);
                return;
            }
            lock (LastHoverGate) LastHoverPoints[__instance] = pt;
            SetField(__instance, "m_HoverObjLine", hit.NativeLine);
            SetField(__instance, "m_HoverObjSegment", hit.NativeSegment);
        }

        // Postfix on STXToolTipExtender.GetRectFromHoverObjects().  While the
        // pointer stays over a comment box, the official tooltip hot area is the
        // painted box itself, so UIElement.HandleAreaToolTip starts the native
        // 500 ms timer and the official tooltip is rendered by TIA.
        static void OnGetTooltipRectPostfix(object __instance, ref Rectangle __result)
        {
            if (__instance == null || !StlSession.Enabled) return;
            object view = NativeReflection.Field(__instance, "m_View");
            if (view == null) return;
            Point pt;
            lock (LastHoverGate)
            {
                if (!LastHoverPoints.TryGetValue(view, out pt)) return;
            }
            HoverTarget hit = FindCommentBox(view, pt);
            if (hit == null) return;
            if (NativeTipLogs < 8)
            {
                NativeTipLogs++;
                Log.Write("STL_NATIVE_TIP view=" + NativeReflection.ViewId(view)
                    + " rect=" + hit.Rect.X + "," + hit.Rect.Y + "," + hit.Rect.Width + "," + hit.Rect.Height);
            }
            __result = new Rectangle((int)Math.Round(hit.Rect.X), (int)Math.Round(hit.Rect.Y),
                (int)Math.Round(hit.Rect.Width), (int)Math.Round(hit.Rect.Height));
        }

        static void NoteVisibility(object view, bool visible)
        {
            lock (ViewVisibility)
            {
                bool previous;
                if (ViewVisibility.TryGetValue(view, out previous) && previous == visible) return;
                ViewVisibility[view] = visible;
            }
            if (VisibilityLogs < 24)
            {
                VisibilityLogs++;
                Log.Write("STL_VISIBLE view=" + NativeReflection.ViewId(view) + " visible=" + visible);
            }
        }

        static string Shorten(string s, int n)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= n) return s ?? "";
            return s.Substring(0, Math.Max(1, n - 3)) + "...";
        }

        static string NormalizeDigits(string s)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            char[] a = s.ToCharArray();
            for (int i = 0; i < a.Length; i++)
                if (a[i] >= '0' && a[i] <= '9') a[i] = '0';
            return new string(a);
        }

        static string ExtractVariableName(string lineText)
        {
            string rest = ExtractOperand(lineText);
            if (string.IsNullOrEmpty(rest)) return null;
            if (rest.Length == 0) return null;
            // 只取变量/定时器符号；常数、时间字面值、S5T/W#16# 等不算变量名。
            if (rest.StartsWith("#") || rest.StartsWith("\""))
                return rest;
            if (rest.StartsWith("%") || rest.StartsWith("DB") || rest.StartsWith("M") || rest.StartsWith("I") || rest.StartsWith("Q"))
            {
                if (rest.IndexOf(' ') < 0) return rest;
            }
            return null;
        }

        static string ExtractOperand(string lineText)
        {
            if (string.IsNullOrEmpty(lineText)) return null;
            string t = lineText.Trim();
            int sp = t.IndexOf(' ');
            if (sp < 0) return null;
            return t.Substring(sp + 1).Trim().TrimEnd(';');
        }

        static string ExtractAddress(string lineText)
        {
            string op = ExtractOperand(lineText);
            if (string.IsNullOrEmpty(op)) return null;
            if (op.StartsWith("#")) return null;
            if (op.StartsWith("\""))
            {
                // TIA 在 STL 中会把 S5 定时器地址显示成自动生成的符号名，这里只还原常见的 T1..T3。
                if (op == "\"Tag_0\"") return "%T1";
                if (op == "\"Tag_1\"") return "%T2";
                if (op == "\"Tag_2\"") return "%T3";
                return null;
            }
            if (op.IndexOf(' ') >= 0) return null;
            // 文字常量/字面值原样作为地址列内容；其他符号操作数没有可推断的绝对地址。
            if (op.Length > 0 && (char.IsDigit(op[0]) || op.StartsWith("W#") || op.StartsWith("B#")
                || op.StartsWith("DW#") || op.StartsWith("S5T#") || op.StartsWith("TRUE")
                || op.StartsWith("FALSE") || op.StartsWith("-")))
                return op;
            return null;
        }

        static string InferKind(string lineText, string value)
        {
            string t = (lineText ?? "").Trim();
            int sp = t.IndexOf(' ');
            string mnemonic = sp > 0 ? t.Substring(0, sp).Trim().ToUpperInvariant() : t.ToUpperInvariant();
            switch (mnemonic)
            {
                case "A": case "AN": case "O": case "ON": case "=": case "S": case "R":
                case "FP": case "FN": case "NOT":
                    return "bool";
                case "+I": case "-I": case "*I": case "/I":
                    return "int";
                case "+D": case "-D": case "*D": case "/D": case "ITD":
                    return "dint";
                case "DTR":
                    return "real";
                case "AW": case "OW": case "SLW": case "SRW":
                    return "word";
                case "SD": case "SE": case "SP": case "SS": case "SF":
                    return "s5time";
            }
            if (mnemonic == "L" || mnemonic == "T")
            {
                string op = ExtractOperand(lineText) ?? "";
                if (op.StartsWith("\"Tag_") || op.StartsWith("S5T#")) return "s5time";
                if (op.StartsWith("DW#")) return "dword";
                if (op.StartsWith("B#")) return "byte";
                if (op.StartsWith("W#")) return "word";
                if (op.StartsWith("16#"))
                {
                    int hd = 0;
                    for (int i = 3; i < op.Length; i++)
                        if (Uri.IsHexDigit(op[i])) hd++;
                    if (hd > 8) return "lword";
                    if (hd > 4) return "dword";
                    return "word";
                }
                if (op.StartsWith("#"))
                {
                    string n = op.Substring(1);
                    if (n.StartsWith("ul", StringComparison.OrdinalIgnoreCase)) return "ulint";
                    if (n.StartsWith("li", StringComparison.OrdinalIgnoreCase)) return "lint";
                    if (n.StartsWith("lr", StringComparison.OrdinalIgnoreCase)) return "lreal";
                    if (n.StartsWith("ws", StringComparison.OrdinalIgnoreCase)) return "wstring";
                    if (n.StartsWith("wc", StringComparison.OrdinalIgnoreCase)) return "wchar";
                    if (n.StartsWith("b", StringComparison.OrdinalIgnoreCase)) return "bool";
                    if (n.StartsWith("w", StringComparison.OrdinalIgnoreCase)) return "word";
                    if (n.StartsWith("di", StringComparison.OrdinalIgnoreCase)
                        || n.StartsWith("d", StringComparison.OrdinalIgnoreCase)) return "dint";
                    if (n.StartsWith("r", StringComparison.OrdinalIgnoreCase)) return "real";
                    if (n.StartsWith("s", StringComparison.OrdinalIgnoreCase)) return "string";
                    if (n.StartsWith("i", StringComparison.OrdinalIgnoreCase)) return "int";
                    // Unknown symbol type: never guess a narrow ceiling that
                    // could clip a legitimately wider STL value.
                    return "";
                }
                if (op.Length > 0 && (char.IsDigit(op[0]) || op[0] == '-' || op[0] == '+'))
                {
                    if (op.IndexOf('.') >= 0 || op.IndexOf('E') >= 0 || op.IndexOf('e') >= 0)
                        return op.Length > 15 ? "lreal" : "real";
                    int digits = 0;
                    for (int i = 0; i < op.Length; i++) if (char.IsDigit(op[i])) digits++;
                    if (digits > 11) return "lint";
                    if (digits > 5) return "dint";
                    return "int";
                }
                return "";
            }
            if (string.IsNullOrEmpty(value)) return "";
            string v = value.Trim();
            if (v.StartsWith("S5T#")) return "s5time";
            if (v.StartsWith("TOD#")) return "tod";
            if (string.Equals(v, "TRUE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(v, "FALSE", StringComparison.OrdinalIgnoreCase)
                || v == "0" || v == "1") return "bool";
            if (v.StartsWith("DW#")) return "dword";
            if (v.StartsWith("B#")) return "byte";
            if (v.StartsWith("W#")) return "word";
            if (v.StartsWith("16#"))
            {
                int hd = 0;
                for (int i = 3; i < v.Length; i++)
                    if (Uri.IsHexDigit(v[i])) hd++;
                if (hd > 8) return "lword";
                if (hd > 4) return "dword";
                return "word";
            }
            if (v.Contains(".") || v.Contains("E+") || v.Contains("E-")) return v.Length > 15 ? "lreal" : "real";
            int vd = 0;
            for (int i = 0; i < v.Length; i++) if (char.IsDigit(v[i])) vd++;
            if (vd > 11) return "lint";
            if (vd > 5) return "dint";
            return "int";
        }

        static int ToInt(object value)
        {
            if (value == null) return 0;
            try { return Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        static string Trim(string s, int n)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= n ? s : s.Substring(0, n) + "...";
        }
    }
}
