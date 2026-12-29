using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

internal static class FlickerCapture
{
    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    static void Click(int x, int y)
    {
        SetCursorPos(x, y); Thread.Sleep(20);
        mouse_event(2, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(30);
        mouse_event(4, 0, 0, 0, UIntPtr.Zero);
    }

    static void Main(string[] args)
    {
        SetProcessDPIAware();
        IntPtr hwnd = new IntPtr(long.Parse(args[0]));
        string dir = args[1];
        int x1 = int.Parse(args[2]), y1 = int.Parse(args[3]);
        int x2 = int.Parse(args[4]), y2 = int.Parse(args[5]);
        int count = int.Parse(args[6]);
        int delayMs = args.Length > 7 ? int.Parse(args[7]) : 0;
        Directory.CreateDirectory(dir);
        RECT rc; GetWindowRect(hwnd, out rc);
        int w = rc.Right - rc.Left, h = rc.Bottom - rc.Top;
        for (int i = 0; i < count; i++)
        {
            Click((i & 1) == 0 ? x1 : x2, (i & 1) == 0 ? y1 : y2);
            Thread.Sleep(delayMs > 0 ? delayMs : 10);
            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                IntPtr hdc = g.GetHdc();
                PrintWindow(hwnd, hdc, 2);
                g.ReleaseHdc(hdc);
                bmp.Save(Path.Combine(dir, "f" + i + ".png"), ImageFormat.Png);
            }
            if (delayMs > 0) Thread.Sleep(100);
        }
        Console.WriteLine("captured " + count + " " + w + "x" + h);
    }
}
