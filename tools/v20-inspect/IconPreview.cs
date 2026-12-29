using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

class IconPreview
{
    static string TiaBin = @"D:\Program Files\Siemens\Automation\Portal V20\bin";

    static Image LoadNativeEye()
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs args)
        {
            try
            {
                string name = new AssemblyName(args.Name).Name + ".dll";
                string path = Path.Combine(TiaBin, name);
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            catch { }
            return null;
        };

        Assembly asm = Assembly.LoadFrom(Path.Combine(TiaBin, "Siemens.Simatic.Lang.BlockEditorFrame.dll"));
        Type gr = asm.GetType("Siemens.Simatic.PlcLanguages.BlockEditorFrame.Resources.GeneralResources", false);
        if (gr == null) throw new Exception("GeneralResources not found");
        PropertyInfo pi = gr.GetProperty("ICO_PE_TbMonitor", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (pi == null) throw new Exception("ICO_PE_TbMonitor property not found");
        object value = pi.GetValue(null, null);
        if (value is Icon) return ((Icon)value).ToBitmap();
        Image img = value as Image;
        if (img != null) return img;
        throw new Exception("ICO_PE_TbMonitor is not Image/Icon: " + (value == null ? "null" : value.GetType().FullName));
    }

    static void AddBar(Graphics g, Brush brush, float x, float y, float w, float h, float r)
    {
        float d = r * 2f;
        using (GraphicsPath path = new GraphicsPath())
        {
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            g.FillPath(brush, path);
        }
    }

    // S = 图标输出边长；所有几何按当前 36px 基准等比缩放（自适应绘制的核心）。
    static Bitmap Render(Image eye, int S, bool currentStyle)
    {
        Bitmap bmp = new Bitmap(S, S, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float k = S / 36f;
            if (currentStyle)
            {
                g.DrawImage(eye, new RectangleF(3 * k, 0, 30 * k, 30 * k));
            }
            else
            {
                // 方案：保持 r116 的几何比例，输出基准从 36 提升到 48；
                // 原生眼睛按 36→48 同比例放大，徽标也按 k 同比例放大。
                g.DrawImage(eye, new RectangleF(3 * k, 0, 30 * k, 30 * k));
            }
            using (SolidBrush navy = new SolidBrush(Color.FromArgb(38, 52, 120)))
            {
                AddBar(g, navy, 3.0f * k, 16.8f * k, 7.2f * k, 2.3f * k, 1.15f * k);
                AddBar(g, navy, 5.1f * k, 21.1f * k, 8.2f * k, 2.3f * k, 1.15f * k);
                AddBar(g, navy, 7.1f * k, 25.4f * k, 5.4f * k, 2.3f * k, 1.15f * k);
            }
        }
        return bmp;
    }

    static void Main()
    {
        try
        {
            Image eye = LoadNativeEye();
            string outDir = @"preview";
            Directory.CreateDirectory(outDir);

            using (Bitmap current = Render(eye, 36, true))
            using (Bitmap proposed = Render(eye, 48, false))
            using (Bitmap preview = new Bitmap(760, 520, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(preview))
            using (Font title = new Font("Microsoft YaHei", 13f, FontStyle.Bold))
            using (Font label = new Font("Microsoft YaHei", 9.5f))
            using (Font small = new Font("Microsoft YaHei", 8.5f))
            using (Brush text = new SolidBrush(Color.FromArgb(30, 30, 30)))
            using (Brush bg = new SolidBrush(Color.FromArgb(240, 240, 240)))
            using (Brush panel = new SolidBrush(Color.FromArgb(250, 250, 250)))
            using (Pen border = new Pen(Color.FromArgb(190, 190, 190)))
            {
                g.Clear(Color.FromArgb(240, 240, 240));
                g.DrawString("SCL 监控工具栏图标 · 放大预览（仅预览，未注入 TIA）", title, text, 24, 18);
                g.DrawString("原生眼睛 + 绿色箭头保持不变；去掉蓝色底色；三条深蓝缩进代码行按同比例放大。", label, text, 24, 52);

                // 1) 当前 r116 实际尺寸
                g.FillRectangle(panel, 28, 96, 190, 160);
                g.DrawRectangle(border, 28, 96, 190, 160);
                g.DrawString("当前 r116 · 36×36（实际大小）", label, text, 40, 106);
                g.DrawImage(current, 86, 142, 36, 36);

                // 2) 建议 48 实际尺寸
                g.FillRectangle(panel, 238, 96, 190, 160);
                g.DrawRectangle(border, 238, 96, 190, 160);
                g.DrawString("建议 · 48×48（实际大小）", label, text, 250, 106);
                g.DrawImage(proposed, 290, 136, 48, 48);

                // 3) 建议 48 放大 4 倍检查细节
                g.FillRectangle(panel, 448, 96, 288, 160);
                g.DrawRectangle(border, 448, 96, 288, 160);
                g.DrawString("建议图标 · 放大 4 倍", label, text, 460, 106);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(proposed, 492, 128, 192, 192);

                // 4) 自适应示意
                g.DrawString("自适应示意：按实际目标尺寸等比重绘（48 / 60 / 72，预计对应 100% / 125% / 150%）", label, text, 24, 282);
                g.FillRectangle(panel, 28, 312, 708, 150);
                g.DrawRectangle(border, 28, 312, 708, 150);
                using (Bitmap s48 = Render(eye, 48, false))
                using (Bitmap s60 = Render(eye, 60, false))
                using (Bitmap s72 = Render(eye, 72, false))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(s48, 88, 356, 48, 48);
                    g.DrawString("48", small, text, 106, 414);
                    g.DrawImage(s60, 248, 348, 60, 60);
                    g.DrawString("60", small, text, 270, 414);
                    g.DrawImage(s72, 408, 340, 72, 72);
                    g.DrawString("72", small, text, 434, 414);
                }
                g.DrawString("说明：当前代码仍是固定 36×36 位图，尚未改为自适应；本图只演示目标方案，未编译、未替换、未注入。", small, text, 24, 478);
                g.DrawString("原生图标资源 ICO_PE_TbMonitor = 48×48；当前组合图被写死为 36×36、眼睛 30×30。", small, text, 24, 496);

                string outPath = Path.Combine(outDir, "icon-preview.png");
                preview.Save(outPath, ImageFormat.Png);
                Console.WriteLine("PREVIEW=" + outPath);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            Environment.Exit(1);
        }
    }
}
