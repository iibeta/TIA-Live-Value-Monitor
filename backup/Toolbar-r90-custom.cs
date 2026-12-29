using System;
using System.Collections;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms;

namespace TiaStMonitor.V20
{
    internal static class ToolbarButton
    {
        static Control sclToolbar;
        static IEnumerable nativeItemsSource;
        static Rectangle toggleBounds = Rectangle.Empty;
        static int nativeRightEdge;
        static ToolTip nativeTip;
        static bool toggleHot, togglePressed;
        static Image nativeIcon;
        static bool iconChecked;
        static bool iconLogged;
        static string lastLayoutKey = "";

        public static void Attach()
        {
            if (sclToolbar != null && !sclToolbar.IsDisposed) return;
            try
            {
                sclToolbar = null;
                foreach (Form f in Application.OpenForms)
                {
                    FindSclToolbar(f);
                    if (sclToolbar != null) break;
                }
                if (sclToolbar == null) { Log.Write("TOOLBAR_NOT_FOUND"); return; }
                DetachOldCopies(sclToolbar);
                sclToolbar.Paint += OnToolbarPaint;
                sclToolbar.MouseMove += OnToolbarMouseMove;
                sclToolbar.MouseDown += OnToolbarMouseDown;
                sclToolbar.MouseUp += OnToolbarMouseUp;
                sclToolbar.MouseLeave += OnToolbarMouseLeave;
                nativeTip = new ToolTip();
                nativeTip.ShowAlways = true;
                UpdateToolbarLayout(sclToolbar);
                sclToolbar.Invalidate();
                Log.Write("TOOLBAR_ATTACHED client=" + sclToolbar.ClientSize + " right=" + nativeRightEdge + " button=" + toggleBounds);
            }
            catch (Exception ex) { Log.Error("toolbar-attach", ex); }
        }

        // 热更新：旧版本 DLL 无法从当前 AppDomain 卸载，但它的工具栏
        // Paint/Mouse 事件还挂在同一个原生工具栏上。先调用旧版本自己的
        // Detach()，避免多层旧图标同时绘制，确保界面显示的是最新图标。
        static void DetachOldCopies(Control bar)
        {
            foreach (Assembly candidate in AppDomain.CurrentDomain.GetAssemblies())
            {
                string an = candidate.GetName().Name ?? "";
                if (!an.StartsWith("TiaStMonitor.EditorPrototype.V20", StringComparison.Ordinal)
                    || candidate == typeof(ToolbarButton).Assembly) continue;
                try
                {
                    Type ot = candidate.GetType("TiaStMonitor.V20.ToolbarButton", false);
                    if (ot == null) continue;
                    FieldInfo sf = ot.GetField("sclToolbar", BindingFlags.Static | BindingFlags.NonPublic);
                    if (sf == null || !object.ReferenceEquals(sf.GetValue(null), bar)) continue;
                    MethodInfo dm = ot.GetMethod("Detach", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (dm == null) continue;
                    dm.Invoke(null, null);
                    Log.Write("TOOLBAR_DETACHED_OLD " + an);
                }
                catch (Exception dex) { Log.Write("TOOLBAR_DETACH_OLD_NOTE " + dex.Message); }
            }
        }

        public static void Detach()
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
            toggleHot = false;
            togglePressed = false;
            nativeIcon = null;
            iconChecked = false;
            iconLogged = false;
            lastLayoutKey = "";
        }

        static void FindSclToolbar(Control c)
        {
            try
            {
                if (sclToolbar != null) return;
                if (c.GetType().FullName == "Siemens.Automation.FrameApplication.WorkbenchFrame.Toolbar"
                    && string.Equals(Convert.ToString(NativeReflection.Field(c, "m_Id")),
                        "Siemens.Simatic.PlcLanguages.SCLEditor.ToolBar", StringComparison.Ordinal))
                {
                    object internalBar = NativeReflection.Field(c, "m_ToolBarInternal");
                    nativeItemsSource = internalBar as IEnumerable;
                    if (nativeItemsSource != null) { sclToolbar = c; return; }
                }
                foreach (Control child in c.Controls) FindSclToolbar(child);
            }
            catch (Exception ex) { Log.Error("toolbar-find", ex); }
        }

        static void UpdateToolbarLayout(Control bar)
        {
            int right = 0;
            int nativeHeight = 0;
            int nativeY = 0;
            object internalBar = NativeReflection.Field(bar, "m_ToolBarInternal");
            object visibleCollection = null;
            try { visibleCollection = NativeReflection.Prop(internalBar, "VisibleItemCollection"); }
            catch { }
            IEnumerable items = visibleCollection as IEnumerable;
            int totalCount = 0;
            if (nativeItemsSource != null)
            {
                foreach (object unused in nativeItemsSource) totalCount++;
            }
            if (items == null) items = nativeItemsSource;
            int visibleCount = 0;
            int[] extended = null;
            try { extended = NativeReflection.Prop(internalBar, "ExtendedItemIndices") as int[]; }
            catch { }
            if (items != null)
            {
                foreach (object item in items)
                {
                    if (item == null) continue;
                    object b = NativeReflection.Field(item, "m_Bounds");
                    if (!(b is Rectangle)) continue;
                    Rectangle bounds = (Rectangle)b;
                    object action = NativeReflection.Field(item, "m_Action");
                    object visible = action == null ? null : NativeReflection.Field(action, "m_Visible");
                    if (visible is bool && !(bool)visible) continue;
                    if (bounds.X < 0 || bounds.Width <= 0 || bounds.Height <= 0) continue;
                    visibleCount++;
                    if (bounds.Right > right) right = bounds.Right;
                    if (nativeHeight == 0 && bounds.Width >= 20 && bounds.Height >= 20)
                    {
                        nativeHeight = bounds.Height;
                        nativeY = bounds.Y;
                    }
                }
            }
            nativeRightEdge = right;
            // 与 TIA V20 原生 SCL 工具栏按钮一致的 36x36 槽位，紧接最后一个原生按钮放置，
            // 不再贴到工具栏最右侧，避免和原生项重叠或视觉脱离。
            int size = nativeHeight >= 20 ? nativeHeight : 36;
            if (size > 48) size = 48;
            int y = nativeHeight >= 20 ? nativeY : Math.Max(0, (bar.ClientSize.Height - size) / 2);
            int x = right > 0 ? right + 2 : 4;
            bool fits = right > 0 && x + size <= bar.ClientSize.Width - 2;
            // 跟随原生工具栏的可见项/扩展溢出状态：原生把项收进扩展菜单，
            // 或没有空间时，本按钮也一起隐藏，不再强行贴边绘制造成重叠。
            toggleBounds = fits ? new Rectangle(x, y, size, size) : Rectangle.Empty;
            string layoutKey = visibleCount + "/" + totalCount + "/" + right + "/"
                + bar.ClientSize.Width + "/" + (extended == null ? 0 : extended.Length) + "/" + toggleBounds;
            if (!string.Equals(layoutKey, lastLayoutKey, StringComparison.Ordinal))
            {
                lastLayoutKey = layoutKey;
                Log.Write("TBLAYOUT visible=" + visibleCount + " total=" + totalCount
                    + " extended=" + (extended == null ? 0 : extended.Length)
                    + " right=" + right + " width=" + bar.ClientSize.Width + " button=" + toggleBounds);
            }
            EnsureNativeIcon();
            if (nativeTip != null)
                nativeTip.SetToolTip(bar, Session.Enabled ? "实时值显示：已启用（点击停用）" : "实时值显示：已停用（点击启用）");
        }

        static Image EnsureNativeIcon()
        {
            if (iconChecked) return nativeIcon;
            iconChecked = true;
            try
            {
                Assembly asm = null;
                foreach (Assembly candidate in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (string.Equals(candidate.GetName().Name, "Siemens.Simatic.Lang.BlockEditorFrame", StringComparison.OrdinalIgnoreCase))
                    { asm = candidate; break; }
                }
                if (asm == null)
                {
                    try { asm = Assembly.Load("Siemens.Simatic.Lang.BlockEditorFrame"); }
                    catch { }
                }
                if (asm == null) return null;
                Type gr = asm.GetType("Siemens.Simatic.PlcLanguages.BlockEditorFrame.Resources.GeneralResources", false);
                if (gr == null) return null;
                string[] names = new string[] { "ICO_PE_TbMonitor", "ICO_IECPL_TbMonitorfromhere" };
                foreach (string name in names)
                {
                    PropertyInfo pi = gr.GetProperty(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    if (pi == null) continue;
                    object value = null;
                    try { value = pi.GetValue(null, null); } catch { }
                    if (value is Icon)
                    {
                        nativeIcon = ((Icon)value).ToBitmap();
                        iconLogged = true;
                        Log.Write("TBICON " + name + " icon " + nativeIcon.Width + "x" + nativeIcon.Height);
                        break;
                    }
                    if (value is Image)
                    {
                        nativeIcon = (Image)value;
                        if (!iconLogged)
                        {
                            iconLogged = true;
                            Log.Write("TBICON " + name + " " + nativeIcon.Width + "x" + nativeIcon.Height);
                        }
                        break;
                    }
                    if (value != null && !iconLogged)
                    {
                        iconLogged = true;
                        Log.Write("TBICON " + name + " type=" + value.GetType().FullName);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("TBICON error " + ex.GetType().Name + ": " + ex.Message);
            }
            return nativeIcon;
        }

        static void DrawNativeToggle(Graphics g, Rectangle r)
        {
            if (g == null || r.Width < 16 || r.Height < 16) return;
            GraphicsState saved = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                if (Session.Enabled || toggleHot || togglePressed)
                {
                    RectangleF box = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
                    Color fill = togglePressed
                        ? Color.FromArgb(205, 225, 247)
                        : (toggleHot ? Color.FromArgb(225, 238, 252) : Color.FromArgb(233, 242, 253));
                    Color border = Color.FromArgb(123, 168, 219);
                    using (GraphicsPath outline = RoundedRectPath(box, 2f))
                    using (SolidBrush paper = new SolidBrush(fill))
                    using (Pen borderPen = new Pen(border, 1f))
                    {
                        g.FillPath(paper, outline);
                        g.DrawPath(borderPen, outline);
                    }
                }

                Image icon = EnsureNativeIcon();
                if (icon != null)
                {
                    int max = Math.Max(8, r.Height - 15);
                    int w = icon.Width, h = icon.Height;
                    if (w > max || h > max)
                    {
                        float k = Math.Min((float)max / w, (float)max / h);
                        w = Math.Max(1, (int)Math.Round(w * k));
                        h = Math.Max(1, (int)Math.Round(h * k));
                    }
                    int ix = r.X + (r.Width - w) / 2;
                    int iy = r.Y + 1 + Math.Max(0, (max - h) / 2);
                    g.DrawImage(icon, new Rectangle(ix, iy, w, h));
                }
                else
                {
                    DrawFallbackMonitor(g, r);
                }

                // 眼睛下方加 SCL 标识，避免和 TIA 自带 ProgramStatus 监控按钮混淆。
                using (Font labelFont = new Font("Segoe UI", Math.Max(7f, r.Height * 0.24f), FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush labelBrush = new SolidBrush(Session.Enabled ? Color.FromArgb(0, 96, 180) : Color.FromArgb(96, 104, 112)))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                    g.DrawString("SCL", labelFont, labelBrush,
                        new RectangleF(r.X, r.Bottom - 12, r.Width, 11), sf);
                }

                // 右上角小绿点表示当前“实时值显示”已启用。
                if (Session.Enabled)
                {
                    int d = Math.Max(4, r.Width / 10);
                    using (SolidBrush dot = new SolidBrush(Color.FromArgb(0, 166, 0)))
                        g.FillEllipse(dot, r.Right - d - 2, r.Y + 2, d, d);
                }
            }
            finally { g.Restore(saved); }
        }

        static void DrawFallbackMonitor(Graphics g, Rectangle r)
        {
            float dim = Math.Min(r.Width, r.Height);
            float w = dim * 0.56f;
            float h = dim * 0.38f;
            float x = r.X + (r.Width - w) / 2f;
            float y = r.Y + (r.Height - h) / 2f - dim * 0.06f;
            float penW = Math.Max(1.1f, dim / 22f);
            Color ink = Color.FromArgb(78, 88, 100);
            using (Pen pen = new Pen(ink, penW))
            {
                pen.LineJoin = LineJoin.Round;
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawRectangle(pen, x, y, w, h);
                float cx = x + w / 2f;
                g.DrawLine(pen, cx, y + h, cx, y + h + dim * 0.11f);
                g.DrawLine(pen, cx - dim * 0.16f, y + h + dim * 0.11f, cx + dim * 0.16f, y + h + dim * 0.11f);
                PointF[] wave = new PointF[] {
                    new PointF(x + w * 0.18f, y + h * 0.58f),
                    new PointF(x + w * 0.35f, y + h * 0.58f),
                    new PointF(x + w * 0.44f, y + h * 0.30f),
                    new PointF(x + w * 0.55f, y + h * 0.76f),
                    new PointF(x + w * 0.64f, y + h * 0.58f),
                    new PointF(x + w * 0.82f, y + h * 0.58f)
                };
                g.DrawLines(pen, wave);
            }
        }

        static GraphicsPath RoundedRectPath(RectangleF rc, float radius)
        {
            float d = radius * 2f;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(rc.X, rc.Y, d, d, 180, 90);
            path.AddArc(rc.Right - d, rc.Y, d, d, 270, 90);
            path.AddArc(rc.Right - d, rc.Bottom - d, d, d, 0, 90);
            path.AddArc(rc.X, rc.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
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
            catch (Exception ex) { Log.Error("toolbar-paint", ex); }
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
            Session.Enabled = !Session.Enabled;
            Session.ClearLayouts();
            Control bar = sender as Control;
            if (bar != null) { UpdateToolbarLayout(bar); bar.Invalidate(toggleBounds); }
            RepaintNative(bar);
            Log.Write("MONITOR_TOGGLE enabled=" + (Session.Enabled ? "true" : "false"));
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
    }
}
