using System;
using System.Drawing;
using System.Drawing.Imaging;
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
            bounds = VirtualBounds();
            return Capture(bounds);
        }

        public static Bitmap Capture(Rectangle screenRect)
        {
            if (screenRect.Width <= 0 || screenRect.Height <= 0)
                throw new ArgumentException("截图区域无效");

            Bitmap bmp = new Bitmap(screenRect.Width, screenRect.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(screenRect.Left, screenRect.Top, 0, 0, screenRect.Size,
                    CopyPixelOperation.SourceCopy);
            }
            return bmp;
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
