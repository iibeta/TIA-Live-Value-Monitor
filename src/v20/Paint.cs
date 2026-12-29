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
            if (g == null || frame == null || frame.Font == null || frame.Spans.Count == 0) return;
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

                    bool isBool = ValueFormat.IsBoolKind(s.Kind);
                    bool isTrue = isBool && string.Equals((s.Value ?? "").Trim(), "TRUE", StringComparison.OrdinalIgnoreCase);
                    SolidBrush wash = isBool && isTrue ? GreenWash : AmberWash;

                    RectangleF textRect = new RectangleF(box.X + 2f, box.Y,
                        Math.Max(1f, box.Width - 4f), box.Height);
                    using (GraphicsPath path = RoundedRect(box, radius))
                    {
                        g.FillPath(wash, path);
                        g.DrawString(s.Value, GetDrawFont(frame.Font, s.Value), InkBlack, textRect, CenterFormat);
                    }
                }
            }
            catch (Exception ex) { Log.Error("paint", ex); }
            finally { try { g.Restore(state); } catch { } }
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
