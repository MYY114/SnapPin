using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SnapPin
{
    internal static class ScreenCapture
    {
        /// <summary>整个虚拟桌面的物理像素范围（含左侧/上方负坐标的副屏）。</summary>
        public static Rectangle VirtualBounds()
        {
            int x = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
            int y = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
            int w = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
            int h = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);

            if (w <= 0 || h <= 0) return SystemInformation.VirtualScreen;
            return new Rectangle(x, y, w, h);
        }

        public static Bitmap CaptureVirtualScreen(out Rectangle bounds)
        {
            return CaptureVirtualScreen(out bounds, false);
        }

        public static Bitmap CaptureVirtualScreen(out Rectangle bounds, bool includeCursor)
        {
            bounds = VirtualBounds();
            return Capture(bounds, includeCursor);
        }

        public static Bitmap Capture(Rectangle screenRect)
        {
            return Capture(screenRect, false);
        }

        public static Bitmap Capture(Rectangle screenRect, bool includeCursor)
        {
            if (screenRect.Width <= 0 || screenRect.Height <= 0)
                throw new ArgumentException("截图区域无效");

            Bitmap bmp = new Bitmap(screenRect.Width, screenRect.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(screenRect.Left, screenRect.Top, 0, 0, screenRect.Size,
                    CopyPixelOperation.SourceCopy);

                if (includeCursor) DrawCursor(g, screenRect);
            }
            return bmp;
        }

        /// <summary>把当前鼠标指针画进截图（按热点对齐）。</summary>
        public static void DrawCursor(Graphics g, Rectangle screenRect)
        {
            NativeMethods.CURSORINFO ci = new NativeMethods.CURSORINFO();
            ci.cbSize = Marshal.SizeOf(typeof(NativeMethods.CURSORINFO));
            if (!NativeMethods.GetCursorInfo(ref ci)) return;
            if ((ci.flags & NativeMethods.CURSOR_SHOWING) == 0) return;

            Point pt = new Point(ci.ptScreenPos.X, ci.ptScreenPos.Y);
            if (!screenRect.Contains(pt)) return;

            NativeMethods.ICONINFO info;
            if (!NativeMethods.GetIconInfo(ci.hCursor, out info)) return;

            try
            {
                int x = pt.X - screenRect.Left - info.xHotspot;
                int y = pt.Y - screenRect.Top - info.yHotspot;

                IntPtr hdc = g.GetHdc();
                try
                {
                    NativeMethods.DrawIconEx(hdc, x, y, ci.hCursor, 0, 0, 0,
                        IntPtr.Zero, 0x0003); // DI_NORMAL
                }
                finally
                {
                    g.ReleaseHdc(hdc);
                }
            }
            finally
            {
                if (info.hbmMask != IntPtr.Zero) NativeMethods.DeleteObject(info.hbmMask);
                if (info.hbmColor != IntPtr.Zero) NativeMethods.DeleteObject(info.hbmColor);
            }
        }

        public static Color GetScreenPixel(Point screenPoint)
        {
            using (Bitmap one = Capture(new Rectangle(screenPoint.X, screenPoint.Y, 1, 1)))
            {
                return one.GetPixel(0, 0);
            }
        }

        public static string ToHex(Color c)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }
    }
}
