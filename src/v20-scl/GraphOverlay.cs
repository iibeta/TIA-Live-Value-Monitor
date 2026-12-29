using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms;

namespace TiaStMonitor.V20
{
    // GRAPH's ActionListControl is a PLITextView, but its grid is painted by
    // ActionList overlays after EditOverlay.DrawStringBuffer. A box drawn in
    // the EditOverlay is therefore covered by the native cells. Keep the
    // boxes for this view and paint them at the start of
    // OverlayManager.Postdraw: the grid/content is already on screen, while
    // the native monitoring panel (also a postdraw overlay) is painted after
    // this prefix and therefore naturally covers our boxes where the panel
    // sits on top. This mirrors SCL/STL layering without touching the native
    // panel or redrawing it.
    internal static class GraphOverlay
    {
        public sealed class Box
        {
            public RectangleF Rect;
            public string Text;
            public bool TrueValue;
            public float FontPx;
            public string FontName;
            public FontStyle FontStyle;
        }

        static readonly Dictionary<object, List<Box>> Boxes =
            new Dictionary<object, List<Box>>(new ViewRefComparer());
        static readonly object Gate = new object();
        static int Logs;

        public static bool IsActionListView(object view)
        {
            if (view == null) return false;
            string name = view.GetType().FullName ?? "";
            return name.IndexOf("GraphEditor.ActionList.View.ActionListControl", StringComparison.Ordinal) >= 0;
        }

        public static void Publish(object view, List<Box> boxes)
        {
            if (!IsActionListView(view)) return;
            lock (Gate)
            {
                if (boxes == null || boxes.Count == 0) Boxes.Remove(view);
                else Boxes[view] = boxes;
            }
            if (Logs < 12)
            {
                Logs++;
                string first = boxes != null && boxes.Count > 0
                    ? boxes[0].Rect.X + "," + boxes[0].Rect.Y + "," + boxes[0].Rect.Width + "," + boxes[0].Rect.Height
                    : "none";
                Log.Write("GRAPH_PUBLISH view=" + NativeReflection.ViewId(view)
                    + " n=" + (boxes == null ? 0 : boxes.Count) + " rect0=" + first
                    + " type=" + view.GetType().FullName);
            }
        }

        public static void OnOverlayManagerPostdrawPrefix(Graphics grfx, object __instance)
        {
            if (__instance == null || grfx == null) return;
            object view = null;
            try { view = NativeReflection.Field(__instance, "m_View"); } catch { }
            if (!IsActionListView(view)) return;
            if (!Session.Enabled || MonitorHub.IsTiaOffline())
            {
                lock (Gate) Boxes.Remove(view);
                return;
            }
            // 一次性消费：只绘制本轮 ValuePainter.Publish 刚发布的帧。
            // TIA GRAPH 原生监控开关关闭后不会触发 MonitorHub/OfflineGate，
            // 且 OnDrawPostfixCore 在无新 DebugManager 帧时不再 Publish；
            // 若缓存不随 Postdraw 消费，OverlayManager 的后续重绘会反复画出旧框，造成监控残留。
            List<Box> boxes;
            lock (Gate)
            {
                if (!Boxes.TryGetValue(view, out boxes) || boxes == null || boxes.Count == 0) return;
                boxes = new List<Box>(boxes);
                Boxes.Remove(view);
            }
            Graphics g = grfx;
            GraphicsState state = g.Save();
            try
            {
                int viewW = ToInt(NativeReflection.Prop(view, "Width"));
                int viewH = ToInt(NativeReflection.Prop(view, "Height"));
                if (viewW <= 0 || viewH <= 0) return;
                Rectangle viewRect = new Rectangle(0, 0, viewW, viewH);
                RectangleF currentClip = g.ClipBounds;
                RectangleF visible = RectangleF.Intersect(currentClip, (RectangleF)viewRect);
                if (visible.Width <= 0 || visible.Height <= 0) return;
                g.SetClip(visible, CombineMode.Intersect);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                foreach (Box b in boxes)
                {
                    if (!b.Rect.IntersectsWith(visible)) continue;
                    using (Font font = new Font(string.IsNullOrEmpty(b.FontName) ? "Segoe UI" : b.FontName,
                        b.FontPx, b.FontStyle, GraphicsUnit.Point))
                    {
                        ValuePainter.DrawValueBox(g, b.Rect, b.Text, b.TrueValue, font);
                    }
                }
                if (Logs < 12)
                {
                    Logs++;
                    Box b0 = boxes[0];
                    Log.Write("GRAPH_PAINT_LAYER view=" + NativeReflection.ViewId(view)
                        + " n=" + boxes.Count + " clip=" + visible
                        + " rect0=" + b0.Rect.X + "," + b0.Rect.Y + "," + b0.Rect.Width + "," + b0.Rect.Height);
                }
            }
            catch (Exception ex) { Log.Error("graph-paint", ex); }
            finally { try { g.Restore(state); } catch { } }
        }

        static int ToInt(object value)
        {
            try { return value == null ? 0 : Convert.ToInt32(value); } catch { return 0; }
        }

        public static void ClearAll()
        {
            lock (Gate) Boxes.Clear();
        }
    }
}
