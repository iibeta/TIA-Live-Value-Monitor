using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace TiaStMonitor.V20
{
    internal static class ValuePainter
    {
        static Font symbolFont;
        static float symbolFontSize = -1f;
        static readonly SolidBrush AmberWash = new SolidBrush(Color.FromArgb(255, 200, 100));
        static readonly SolidBrush GreenWash = new SolidBrush(Color.FromArgb(198, 255, 214));
        static readonly SolidBrush InkBlack = new SolidBrush(Color.Black);
        static readonly StringFormat CenterFormat = CreateValueFormat();

        static StringFormat CreateValueFormat()
        {
            StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone();
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Center;
            sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
            sf.Trimming = StringTrimming.None;
            return sf;
        }

        static Font GetDrawFont(Font baseFont, string text)
        {
            if (string.IsNullOrEmpty(text) || (text.IndexOf('►') < 0 && text.IndexOf('→') < 0 && text.IndexOf('─') < 0))
                return baseFont;
            try
            {
                if (symbolFont == null || Math.Abs(symbolFontSize - baseFont.SizeInPoints) > 0.01f)
                {
                    if (symbolFont != null) symbolFont.Dispose();
                    symbolFont = new Font("Segoe UI Symbol", baseFont.SizeInPoints, baseFont.Style, GraphicsUnit.Point);
                    symbolFontSize = baseFont.SizeInPoints;
                }
                return symbolFont;
            }
            catch { return baseFont; }
        }

        public static void Paint(Graphics g, FrameInfo frame)
        {
            bool graphView = frame != null && GraphOverlay.IsActionListView(frame.View);
            List<GraphOverlay.Box> graphBoxes = graphView ? new List<GraphOverlay.Box>() : null;
            if (g == null || frame == null || frame.Font == null)
            {
                if (graphView) GraphOverlay.Publish(frame.View, graphBoxes);
                return;
            }
            GraphicsState state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                int h = Math.Max(4, frame.LinePx - 2);
                float radius = Math.Min(2.5f, h / 4f);
                foreach (SpanInfo s in frame.Spans)
                {
                    if (string.IsNullOrEmpty(s.Value)) continue;
                    int w = s.Width;
                    if (w < 6 || h < 4) continue;
                    RectangleF box = new RectangleF(s.DrawX, s.RowY + 1, w, h);
                    // ActionList's overlay Graphics carries a large origin
                    // translation, while PLITextView.OnPaint uses plain client
                    // coordinates. Use the raw box for this view so the
                    // OnPaint postfix draws where the grid really is.
                    RectangleF clientBox = graphBoxes != null ? box : MapBoxToClient(s, box);

                    bool isBool = ValueFormat.IsBoolKind(s.Kind);
                    bool isTrue = isBool && string.Equals((s.Value ?? "").Trim(), "TRUE", StringComparison.OrdinalIgnoreCase);
                       if (graphBoxes != null)
                       {
                           GraphOverlay.Box gb = new GraphOverlay.Box();
                           gb.Rect = clientBox;
                           gb.Text = s.Value;
                           gb.TrueValue = isTrue;
                           gb.FontPx = frame.Font.SizeInPoints;
                           gb.FontName = frame.Font.Name;
                           gb.FontStyle = frame.Font.Style;
                           graphBoxes.Add(gb);
                       }
                       else
                       {
                           // Graph ActionList draws through PLITextView.OnPaint;
                           // drawing here as well leaves duplicate/stray boxes
                           // under the ActionList transform.
                           DrawValueBox(g, box, s.Value, isTrue, frame.Font);
                       }
                }
            }
            catch (Exception ex) { Log.Error("paint", ex); }
            finally { try { g.Restore(state); } catch { } }
            if (graphBoxes != null) GraphOverlay.Publish(frame.View, graphBoxes);
        }

        internal static void DrawValueBox(Graphics g, RectangleF box, string text, bool trueValue, Font font)
        {
            if (g == null || string.IsNullOrEmpty(text) || font == null) return;
            int h = Math.Max(4, (int)Math.Round(box.Height));
            float radius = Math.Min(2.5f, h / 4f);
            SolidBrush wash = trueValue ? GreenWash : AmberWash;
            RectangleF textRect = new RectangleF(box.X + 2f, box.Y,
                Math.Max(1f, box.Width - 4f), box.Height);
            using (GraphicsPath path = RoundedRect(box, radius))
            {
                g.FillPath(wash, path);
                g.DrawString(text, GetDrawFont(font, text), InkBlack, textRect, CenterFormat);
            }
        }

        // Baked glyph/paint coordinates can include TIA's own scale and origin
        // matrix; the mouse hook receives coordinates in the view's client
        // space. Map all four corners so the hover hit test matches the pixels
        // that were actually painted.
        static RectangleF MapBoxToClient(SpanInfo s, RectangleF box)
        {
            float x1 = box.Left * s.GfxM11 + box.Top * s.GfxM21 + s.GfxDx;
            float y1 = box.Left * s.GfxM12 + box.Top * s.GfxM22 + s.GfxDy;
            float x2 = box.Right * s.GfxM11 + box.Bottom * s.GfxM21 + s.GfxDx;
            float y2 = box.Right * s.GfxM12 + box.Bottom * s.GfxM22 + s.GfxDy;
            float x = Math.Min(x1, x2);
            float y = Math.Min(y1, y2);
            return new RectangleF(x, y, Math.Abs(x2 - x1), Math.Abs(y2 - y1));
        }

        static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            GraphicsPath p = new GraphicsPath();
            if (d < 1f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}
