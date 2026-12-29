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
            IEnumerable items = nativeItemsSource;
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
                    if (bounds.Right > right) right = bounds.Right;
                }
            }
            nativeRightEdge = right;
            int size = 24;
            int x = bar.ClientSize.Width - size - 4;
            int afterNative = right > 0 ? right + 2 : 4;
            if (x < afterNative) x = Math.Min(bar.ClientSize.Width - size, afterNative);
            int y = Math.Max(0, (bar.ClientSize.Height - size) / 2);
            toggleBounds = new Rectangle(x, y, size, size);
            if (nativeTip != null)
                nativeTip.SetToolTip(bar, Session.Enabled ? "实时值显示：已启用（点击停用）" : "实时值显示：已停用（点击启用）");
        }

        static void DrawNativeToggle(Graphics g, Rectangle r)
        {
            if (g == null || r.Width < 16 || r.Height < 16) return;
            GraphicsState saved = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                if (Session.Enabled || toggleHot)
                {
                    RectangleF box = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
                    Color paper = Session.Enabled
                        ? (toggleHot ? Color.FromArgb(191, 222, 255) : Color.FromArgb(211, 234, 255))
                        : (togglePressed ? Color.FromArgb(202, 222, 247) : Color.FromArgb(231, 242, 253));
                    Color border = Session.Enabled ? Color.FromArgb(30, 120, 215) : Color.FromArgb(121, 164, 211);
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

                // 按 SVG viewBox 0 0 24 24 等比缩放并居中；按钮随 TIA 工具栏 DPI 缩放。
                float k = Math.Min(r.Width, r.Height) / 24f;
                float ox = r.X + (r.Width - 24f * k) / 2f;
                float oy = r.Y + (r.Height - 24f * k) / 2f;

                using (GraphicsPath lens1 = RoundedRectPath(ScaleRect(1.5f, 1.8f, 7.8f, 5.4f, ox, oy, k), 2.6f * k))
                using (GraphicsPath lens2 = RoundedRectPath(ScaleRect(13.4f, 1.8f, 7.8f, 5.4f, ox, oy, k), 2.6f * k))
                using (SolidBrush white = new SolidBrush(Color.FromArgb(255, 255, 255)))
                using (Pen dark = new Pen(Color.FromArgb(0x33, 0x37, 0x3B), 1.5f * k))
                {
                    dark.LineJoin = LineJoin.Round;
                    g.FillPath(white, lens1);
                    g.FillPath(white, lens2);
                    g.DrawPath(dark, lens1);
                    g.DrawPath(dark, lens2);
                }

                using (Pen dark = new Pen(Color.FromArgb(0x33, 0x37, 0x3B), 1.5f * k))
                using (GraphicsPath bridge = new GraphicsPath())
                using (GraphicsPath temple = new GraphicsPath())
                {
                    dark.StartCap = LineCap.Round;
                    dark.EndCap = LineCap.Round;
                    dark.LineJoin = LineJoin.Round;
                    bridge.AddBezier(P(9.3f, 4.3f, ox, oy, k), P(10.4f, 3.4f, ox, oy, k),
                        P(12.3f, 3.4f, ox, oy, k), P(13.4f, 4.3f, ox, oy, k));
                    temple.AddLine(P(21.2f, 4.0f, ox, oy, k), P(23.0f, 2.9f, ox, oy, k));
                    g.DrawPath(dark, bridge);
                    g.DrawPath(dark, temple);
                }

                PointF[] triangle = {
                    P(2.2f, 12.6f, ox, oy, k), P(8.8f, 16.8f, ox, oy, k), P(2.2f, 21.0f, ox, oy, k)
                };
                using (SolidBrush green = new SolidBrush(Color.FromArgb(0x00, 0xA6, 0x00)))
                using (Pen edge = new Pen(Color.FromArgb(0x00, 0x75, 0x00), 0.8f * k))
                {
                    edge.LineJoin = LineJoin.Round;
                    g.FillPolygon(green, triangle);
                    g.DrawPolygon(edge, triangle);
                }

                Color steel = Color.FromArgb(0x2B, 0x5C, 0x8A);
                using (Pen bracePen = new Pen(steel, 1.45f * k))
                using (GraphicsPath left = new GraphicsPath())
                using (GraphicsPath right = new GraphicsPath())
                {
                    bracePen.StartCap = LineCap.Round;
                    bracePen.EndCap = LineCap.Round;
                    bracePen.LineJoin = LineJoin.Round;
                    left.StartFigure();
                    left.AddBezier(P(16.2f, 12.6f, ox, oy, k), P(15.1f, 12.6f, ox, oy, k), P(14.8f, 13.3f, ox, oy, k), P(14.8f, 14.4f, ox, oy, k));
                    left.AddLine(P(14.8f, 14.4f, ox, oy, k), P(14.8f, 15.8f, ox, oy, k));
                    left.AddBezier(P(14.8f, 15.8f, ox, oy, k), P(14.8f, 16.5f, ox, oy, k), P(14.5f, 16.8f, ox, oy, k), P(14.0f, 16.9f, ox, oy, k));
                    left.AddBezier(P(14.0f, 16.9f, ox, oy, k), P(14.5f, 17.0f, ox, oy, k), P(14.8f, 17.3f, ox, oy, k), P(14.8f, 18.0f, ox, oy, k));
                    left.AddLine(P(14.8f, 18.0f, ox, oy, k), P(14.8f, 19.4f, ox, oy, k));
                    left.AddBezier(P(14.8f, 19.4f, ox, oy, k), P(14.8f, 20.5f, ox, oy, k), P(15.1f, 21.2f, ox, oy, k), P(16.2f, 21.2f, ox, oy, k));

                    right.StartFigure();
                    right.AddBezier(P(20.8f, 12.6f, ox, oy, k), P(21.9f, 12.6f, ox, oy, k), P(22.2f, 13.3f, ox, oy, k), P(22.2f, 14.4f, ox, oy, k));
                    right.AddLine(P(22.2f, 14.4f, ox, oy, k), P(22.2f, 15.8f, ox, oy, k));
                    right.AddBezier(P(22.2f, 15.8f, ox, oy, k), P(22.2f, 16.5f, ox, oy, k), P(22.5f, 16.8f, ox, oy, k), P(23.0f, 16.9f, ox, oy, k));
                    right.AddBezier(P(23.0f, 16.9f, ox, oy, k), P(22.5f, 17.0f, ox, oy, k), P(22.2f, 17.3f, ox, oy, k), P(22.2f, 18.0f, ox, oy, k));
                    right.AddLine(P(22.2f, 18.0f, ox, oy, k), P(22.2f, 19.4f, ox, oy, k));
                    right.AddBezier(P(22.2f, 19.4f, ox, oy, k), P(22.2f, 20.5f, ox, oy, k), P(21.9f, 21.2f, ox, oy, k), P(20.8f, 21.2f, ox, oy, k));
                    g.DrawPath(bracePen, left);
                    g.DrawPath(bracePen, right);
                }
                using (Pen linePen = new Pen(steel, 1.3f * k))
                {
                    linePen.StartCap = LineCap.Round;
                    linePen.EndCap = LineCap.Round;
                    g.DrawLine(linePen, P(16.8f, 14.7f, ox, oy, k), P(20.2f, 14.7f, ox, oy, k));
                    g.DrawLine(linePen, P(16.6f, 16.9f, ox, oy, k), P(20.4f, 16.9f, ox, oy, k));
                    g.DrawLine(linePen, P(16.8f, 19.1f, ox, oy, k), P(19.9f, 19.1f, ox, oy, k));
                }
            }
            finally { g.Restore(saved); }
        }

        static PointF P(float x, float y, float ox, float oy, float k)
        {
            return new PointF(ox + x * k, oy + y * k);
        }

        static RectangleF ScaleRect(float x, float y, float w, float h, float ox, float oy, float k)
        {
            return new RectangleF(ox + x * k, oy + y * k, w * k, h * k);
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
