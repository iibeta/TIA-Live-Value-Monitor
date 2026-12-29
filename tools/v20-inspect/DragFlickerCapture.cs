using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

internal static class DragFlickerCapture
{
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    static void Shot(string dir, ref int index, Rectangle region)
    {
        using (Bitmap bmp = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.CopyFromScreen(region.Location, Point.Empty, region.Size);
            bmp.Save(Path.Combine(dir, "f" + (index++).ToString("D3") + ".png"), ImageFormat.Png);
        }
    }

    static void Main(string[] args)
    {
        SetProcessDPIAware();
        string dir = args[0];
        int x1 = int.Parse(args[1]), y = int.Parse(args[2]);
        int x2 = int.Parse(args[3]);
        int steps = int.Parse(args[4]);
        Directory.CreateDirectory(dir);
        Rectangle region = new Rectangle(700, 900, 1300, 50);
        int index = 0;
        SetCursorPos(x1, y); Thread.Sleep(150);
        Shot(dir, ref index, region);
        mouse_event(2, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(120);
        Shot(dir, ref index, region);
        for (int i = 1; i <= steps; i++)
        {
            int x = x1 + (x2 - x1) * i / steps;
            SetCursorPos(x, y); Thread.Sleep(25);
            Shot(dir, ref index, region);
            Thread.Sleep(15);
        }
        mouse_event(4, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(150);
        Shot(dir, ref index, region);
        Console.WriteLine("captured " + index);
    }
}
