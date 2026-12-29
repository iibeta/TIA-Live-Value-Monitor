using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

internal static class ScreenFlickerCapture
{
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    static void Click(int x, int y)
    {
        SetCursorPos(x, y); Thread.Sleep(15);
        mouse_event(2, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(20);
        mouse_event(4, 0, 0, 0, UIntPtr.Zero);
    }

    static void Main(string[] args)
    {
        SetProcessDPIAware();
        string dir = args[0];
        int x1 = int.Parse(args[1]), y1 = int.Parse(args[2]);
        int x2 = int.Parse(args[3]), y2 = int.Parse(args[4]);
        int clicks = int.Parse(args[5]), frames = int.Parse(args[6]);
        Rectangle region = new Rectangle(700, 900, 1300, 50);
        Directory.CreateDirectory(dir);
        int index = 0;
        for (int c = 0; c < clicks; c++)
        {
            Click((c & 1) == 0 ? x1 : x2, (c & 1) == 0 ? y1 : y2);
            for (int f = 0; f < frames; f++)
            {
                using (Bitmap bmp = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(region.Location, Point.Empty, region.Size);
                    bmp.Save(Path.Combine(dir, "f" + (index++) + ".png"), ImageFormat.Png);
                }
                Thread.Sleep(4);
            }
            Thread.Sleep(150);
        }
        Console.WriteLine("captured " + index);
    }
}
