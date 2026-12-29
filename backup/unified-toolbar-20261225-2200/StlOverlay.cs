using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using HarmonyLib;

namespace TiaStMonitor.V20
{
    internal static class StlSession
    {
        public const string PatchId = "tia-st-monitor.editor.v20.stl";
        public const string Version = "stl-v20-port-29-noactivate-tip";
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
                MethodInfo redraw = viewType.GetMethod("Redraw",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new Type[] { typeof(PaintEventArgs) }, null);
                if (redraw == null) throw new MissingMethodException("STXView.Redraw(PaintEventArgs)");

                try { new Harmony(StlSession.PatchId).UnpatchAll(StlSession.PatchId); } catch { }
                harmony = new Harmony(StlSession.PatchId);
                MethodInfo post = typeof(StlOverlay).GetMethod("OnRedrawPostfix",
                    BindingFlags.Static | BindingFlags.NonPublic);
                harmony.Patch(redraw, postfix: new HarmonyMethod(post));
                PatchMouseHooks(viewType, harmony);
                Log.Write("STL_PATCHED view=" + viewType.FullName + " method=" + redraw.Name);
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

        static void PatchMouseHooks(Type viewType, Harmony harmony)
        {
            try
            {
                MethodInfo move = viewType.GetMethod("OnMouseMove",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new Type[] { typeof(MouseEventArgs) }, null);
                if (move != null)
                {
                    MethodInfo post = typeof(StlOverlay).GetMethod("OnMouseMovePostfix",
                        BindingFlags.Static | BindingFlags.NonPublic);
                    if (post != null) harmony.Patch(move, postfix: new HarmonyMethod(post));
                }
                foreach (MethodInfo leave in viewType.GetMethods(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (leave.Name != "OnMouseLeave") continue;
                    MethodInfo post = typeof(StlOverlay).GetMethod("OnMouseLeavePostfix",
                        BindingFlags.Static | BindingFlags.NonPublic);
                    if (post != null) harmony.Patch(leave, postfix: new HarmonyMethod(post));
                }
            }
            catch (Exception ex) { Log.Error("stl-mouse-hooks", ex); }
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
        static readonly Dictionary<object, List<StlBox>> BoxesByView = new Dictionary<object, List<StlBox>>(new StlRefComparer());
        static Form TipForm;
        static Label TipLabel;
        static bool TipVisible;
        static string LastTipText;
        static DateTime LastTipShown;
        static int MouseMoveLogs;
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
            public string Tooltip;
        }

        sealed class PopupTipForm : Form
        {
            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= 0x08000000 | 0x00000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
                    return cp;
                }
            }

            protected override void WndProc(ref Message m)
            {
                // Never steal keyboard focus from TIA when the hover tip appears.
                if (m.Msg == 0x0021) { m.Result = (IntPtr)3; return; } // WM_MOUSEACTIVATE -> MA_NOACTIVATE
                base.WndProc(ref m);
            }
        }

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr hWnd);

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

        static void OnRedrawPostfix(object __instance, PaintEventArgs e)
        {
            if (!StlSession.Enabled || __instance == null || e == null || e.Graphics == null) return;
            try
            {
                object debugMode = NativeReflection.Field(__instance, "m_DebugMode");
                if (!(debugMode is bool) || !(bool)debugMode) return;
                object dm = NativeReflection.Field(__instance, "m_DebugManager");
                if (dm == null) return;

                object cm = NativeReflection.Field(__instance, "m_ContentManager");
                if (cm == null) return;
                object factory = NativeReflection.Prop(cm, "LineFactory");
                if (factory == null) return;
                int count = ToInt(NativeReflection.Prop(factory, "Count"));
                if (count <= 0 || count > 20000) return;

                EnsureMethods(dm, factory, __instance);
                if (getLineMethod == null || getIdentifierMethod == null || getDisplayStringMethod == null) return;

                int viewH = ToInt(NativeReflection.Prop(__instance, "Height"));
                int viewW = ToInt(NativeReflection.Prop(__instance, "Width"));
                if (viewH <= 0 || viewW <= 0) return;
                int leftBorder = ToInt(NativeReflection.Field(__instance, "m_LeftBorder"));
                int topBorder = ToInt(NativeReflection.Field(__instance, "m_TopBorder"));
                bool firstLog;
                lock (LoggedViews) { firstLog = !LoggedViews.ContainsKey(__instance); }
                if (firstLog) { lock (LoggedViews) { LoggedViews[__instance] = true; } }
                bool firstLiveLog = false;
                if (!firstLog)
                {
                    lock (LoggedLiveViews)
                    {
                        firstLiveLog = !LoggedLiveViews.ContainsKey(__instance);
                        if (firstLiveLog) LoggedLiveViews[__instance] = true;
                    }
                }

                List<StlBox> boxes = new List<StlBox>();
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
                    if ((firstLog || firstLiveLog) && samples.Count < 40)
                        samples.Add(i + ":[" + Trim(lineText, 40) + "]=(" + allValues + ")");
                    int boxH = Math.Max(12, lineH);
                    float fs = Math.Max(10f, Math.Min(13f, lineH * 0.56f));
                    Font font = GetFont((int)Math.Round(fs));
                    int gapPx = (int)Math.Ceiling(e.Graphics.MeasureString("  ", font, 1000, CenterFormat).Width);
                    if (gapPx < 5) gapPx = 5;
                    int firstGapPx = (int)Math.Ceiling(e.Graphics.MeasureString("      ", font, 1000, CenterFormat).Width);
                    if (firstGapPx < 18) firstGapPx = 18;
                    int nextX = leftBorder + maxX + firstGapPx;
                    bool longCommentTest = !string.IsNullOrEmpty(StlSession.StateDir)
                        && File.Exists(Path.Combine(StlSession.StateDir, "long-comment-test.flag"));
                    string lineComment = GetNativeLineComment(__instance, line);
                    if (!string.IsNullOrWhiteSpace(lineComment))
                    {
                        lineComment = lineComment.Replace("\r", " ").Replace("\n", " ").Trim();
                        AddBox(boxes, e.Graphics, font, boxH, screenY, ref nextX, viewW,
                            "变量信息: " + Shorten(lineComment, 26), false, 3, null, "变量信息: " + lineComment);
                    }
                    if (longCommentTest)
                    {
                        string varName = ExtractVariableName(lineText);
                        if (varName != null)
                        {
                            string varText = "变量信息: " + Shorten(varName, 16)
                                + " 中文备注：这是一个很长的变量说明用于测试显示效果";
                            AddBox(boxes, e.Graphics, font, boxH, screenY, ref nextX, viewW,
                                Shorten(varText, 60), false, 3);
                        }
                    }
                    string address = ExtractAddress(lineText);
                    if (address != null)
                    {
                        string addrText = "地址: " + Shorten(address, 24);
                        if (longCommentTest)
                            addrText += "（地址中文备注：测试长中文备注显示效果）";
                        AddBox(boxes, e.Graphics, font, boxH, screenY, ref nextX, viewW,
                            Shorten(addrText, 60), false, 4);
                    }
                    if (colRlo != null)
                    {
                        bool rloOn = rloTrue || string.Equals(colRlo.Trim(), "1", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(colRlo.Trim(), "TRUE", StringComparison.OrdinalIgnoreCase);
                        string rloRef = e.Graphics.MeasureString("RLO: 0", font, 1000, CenterFormat).Width
                            >= e.Graphics.MeasureString("RLO: 1", font, 1000, CenterFormat).Width ? "RLO: 0" : "RLO: 1";
                        AddBox(boxes, e.Graphics, font, boxH, screenY, ref nextX, viewW,
                            "RLO: " + Shorten(colRlo, 12), rloOn, 0, rloRef);
                    }
                    if (colValue != null)
                    {
                        string valueText = "值: " + Shorten(colValue, 36);
                        string valueRef = null;
                        try
                        {
                            string kind = InferKind(lineText, colValue);
                            string wr = ValueFormat.WidthReference(kind, colValue);
                            if (!string.IsNullOrEmpty(wr)) valueRef = "值: " + Shorten(wr, 36);
                        }
                        catch { }
                        AddBox(boxes, e.Graphics, font, boxH, screenY, ref nextX, viewW,
                            valueText, valueTrue, 1, valueRef);
                    }
                    if (colExtra != null)
                    {
                        string extraRef = NormalizeDigits(colExtra);
                        AddBox(boxes, e.Graphics, font, boxH, screenY, ref nextX, viewW,
                            "额外: " + Shorten(colExtra, 46), false, 2, "额外: " + Shorten(extraRef, 46));
                    }
                }
                if (firstLog)
                {
                    string sample = "";
                    for (int i = 0; i < samples.Count; i++) { if (i > 0) sample += " ; "; sample += samples[i]; }
                    Log.Write("STL_VIEW lines=" + count + " boxes=" + boxes.Count + " sample=" + sample);
                }
                else if (firstLiveLog && boxes.Count > 0)
                {
                    string liveSample = "";
                    for (int i = 0; i < samples.Count; i++) { if (i > 0) liveSample += " ; "; liveSample += samples[i]; }
                    Log.Write("STL_LIVE lines=" + count + " boxes=" + boxes.Count + " sample=" + liveSample);
                }
                lock (BoxesByView)
                {
                    if (boxes.Count > 0) BoxesByView[__instance] = boxes;
                    else BoxesByView.Remove(__instance);
                }
                if (boxes.Count == 0) return;
                PaintBoxes(e.Graphics, boxes);
            }
            catch (Exception ex) { Log.Error("stl-postfix", ex); }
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
                        else brush = NeutralFill;
                        g.FillPath(brush, path);
                        if (b.Kind >= 2)
                            g.DrawPath(NeutralBorder, path);
                        RectangleF textRect = new RectangleF(b.Rect.X + 2f, b.Rect.Y,
                            Math.Max(1f, b.Rect.Width - 4f), b.Rect.Height);
                        Rectangle drawRect = Rectangle.Round(b.Rect);
                        drawRect.X += 4;
                        drawRect.Width -= 8;
                        g.DrawString(b.Text, GetFont(b.FontPx), InkBlack, drawRect, CenterFormat);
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

        static void AddBox(List<StlBox> boxes, Graphics g, Font font, int boxH,
            int screenY, ref int nextX, int viewW, string text, bool trueValue, int kind,
            string minWidthText = null, string tooltip = null)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            float measuredWidth = g.MeasureString(text, font, 1000, CenterFormat).Width;
            if (!string.IsNullOrEmpty(minWidthText))
            {
                float refWidth = g.MeasureString(minWidthText, font, 1000, CenterFormat).Width;
                if (refWidth > measuredWidth) measuredWidth = refWidth;
            }
            // 给中文/十六进制字面量留足右侧余量，避免最后一个字符贴到下一框。
            int boxW = (int)Math.Ceiling(measuredWidth) + 24;
            if (nextX + boxW > viewW - 2) return;
            StlBox box = new StlBox();
            box.Rect = new RectangleF(nextX, screenY, boxW, boxH);
            box.Text = text;
            box.TrueValue = trueValue;
            box.Kind = kind;
            box.FontPx = (int)Math.Round(font.Size);
            box.Tooltip = tooltip;
            boxes.Add(box);
            int gapPx = (int)Math.Ceiling(g.MeasureString("  ", font, 1000, CenterFormat).Width);
            if (gapPx < 5) gapPx = 5;
            nextX += boxW + gapPx;
        }

        static void OnMouseMovePostfix(object __instance, MouseEventArgs e)
        {
            if (!StlSession.Enabled || __instance == null || e == null) { HideTip(); return; }
            try
            {
                List<StlBox> boxes = null;
                lock (BoxesByView) { BoxesByView.TryGetValue(__instance, out boxes); }
                if (boxes == null) { HideTip(); return; }
                StlBox hit = null;
                for (int i = 0; i < boxes.Count; i++)
                {
                    StlBox b = boxes[i];
                    if (!string.IsNullOrEmpty(b.Tooltip) && b.Rect.Contains(e.X, e.Y)) { hit = b; break; }
                }
                if (MouseMoveLogs < 12)
                {
                    MouseMoveLogs++;
                    Log.Write("STL_MOUSE x=" + e.X + " y=" + e.Y + " boxes=" + boxes.Count + " hit=" + (hit != null));
                }
                if (hit == null) { HideTip(); return; }
                ShowTip(hit.Tooltip);
            }
            catch { }
        }

        static void OnMouseLeavePostfix(object __instance)
        {
            HideTip();
        }

        static void EnsureTipForm()
        {
            if (TipForm != null && !TipForm.IsDisposed) return;
            TipVisible = false;
            TipLabel = new Label();
            TipLabel.AutoSize = true;
            TipLabel.MaximumSize = new Size(680, 0);
            TipLabel.BackColor = Color.FromArgb(255, 255, 225);
            TipLabel.ForeColor = Color.Black;
            TipLabel.Padding = new Padding(8, 6, 8, 6);
            TipLabel.UseMnemonic = false;
            TipForm = new PopupTipForm();
            TipForm.FormBorderStyle = FormBorderStyle.None;
            TipForm.ShowInTaskbar = false;
            TipForm.ControlBox = false;
            TipForm.MaximizeBox = false;
            TipForm.MinimizeBox = false;
            TipForm.TopMost = true;
            TipForm.StartPosition = FormStartPosition.Manual;
            TipForm.BackColor = Color.FromArgb(255, 255, 225);
            TipForm.Controls.Add(TipLabel);
            TipForm.AutoSize = true;
            TipForm.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            TipForm.Padding = new Padding(1);
            TipForm.Paint += delegate(object sender, PaintEventArgs pe)
            {
                using (Pen border = new Pen(Color.FromArgb(160, 160, 160)))
                    pe.Graphics.DrawRectangle(border, 0, 0, TipForm.Width - 1, TipForm.Height - 1);
            };
        }

        static void ShowTip(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (text == LastTipText && (DateTime.UtcNow - LastTipShown).TotalMilliseconds < 3000) return;
            try
            {
                EnsureTipForm();
                TipLabel.Text = text;
                TipForm.PerformLayout();
                Size preferred = TipForm.GetPreferredSize(Size.Empty);
                if (preferred.Width < 20 || preferred.Height < 12) preferred = TipForm.Size;
                Point p = Cursor.Position;
                p.Offset(14, 18);
                Screen scr = Screen.FromPoint(p);
                if (p.X + preferred.Width > scr.WorkingArea.Right) p.X = scr.WorkingArea.Right - preferred.Width;
                if (p.Y + preferred.Height > scr.WorkingArea.Bottom) p.Y = scr.WorkingArea.Bottom - preferred.Height;
                TipForm.Location = p;
                TipForm.Size = preferred;
                IntPtr foregroundBeforeTip = GetForegroundWindow();
                IntPtr hwnd = TipForm.Handle;
                if (hwnd != IntPtr.Zero)
                {
                    // Creating the first handle of the top-most form can activate it
                    // inside WinForms; hand the foreground straight back to TIA.
                    if (foregroundBeforeTip != IntPtr.Zero && foregroundBeforeTip != hwnd)
                        SetForegroundWindow(foregroundBeforeTip);
                    // ShowWindow(SW_SHOWNOACTIVATE) shows the tooltip without pulling
                    // keyboard focus away from the live STL editor.
                    ShowWindow(hwnd, 4); // SW_SHOWNOACTIVATE
                    SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0,
                        0x0002 | 0x0001 | 0x0010); // NOMOVE | NOSIZE | NOACTIVATE -> topmost
                    TipVisible = true;
                }
                LastTipText = text;
                LastTipShown = DateTime.UtcNow;
            }
            catch (Exception ex) { Log.Error("stl-tip", ex); }
        }

        static void HideTip()
        {
            try
            {
                if (TipForm != null && !TipForm.IsDisposed && TipVisible)
                {
                    IntPtr hwnd = TipForm.Handle;
                    if (hwnd != IntPtr.Zero) ShowWindow(hwnd, 0); // SW_HIDE
                    TipVisible = false;
                }
                LastTipText = null;
            }
            catch { }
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
                if (op.StartsWith("W#") || op.StartsWith("B#") || op.StartsWith("16#")) return "word";
                if (op.StartsWith("#"))
                {
                    string n = op.Substring(1);
                    if (n.StartsWith("b", StringComparison.OrdinalIgnoreCase)) return "bool";
                    if (n.StartsWith("w", StringComparison.OrdinalIgnoreCase)) return "word";
                    if (n.StartsWith("di", StringComparison.OrdinalIgnoreCase)
                        || n.StartsWith("d", StringComparison.OrdinalIgnoreCase)) return "dint";
                    if (n.StartsWith("r", StringComparison.OrdinalIgnoreCase)) return "real";
                    if (n.StartsWith("s", StringComparison.OrdinalIgnoreCase)) return "string";
                    return "int";
                }
                return "int";
            }
            if (string.IsNullOrEmpty(value)) return "";
            string v = value.Trim();
            if (v.StartsWith("S5T#")) return "s5time";
            if (v.StartsWith("TOD#")) return "tod";
            if (string.Equals(v, "TRUE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(v, "FALSE", StringComparison.OrdinalIgnoreCase)
                || v == "0" || v == "1") return "bool";
            if (v.StartsWith("16#") || v.StartsWith("W#") || v.StartsWith("DW#") || v.StartsWith("B#"))
                return v.Contains("_") ? "dword" : "word";
            if (v.Contains(".") || v.Contains("E+") || v.Contains("E-")) return "real";
            if (v.Length > 6) return "dint";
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
