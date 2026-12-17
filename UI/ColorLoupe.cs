using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace SnapPin
{
    /// <summary>
    /// 取色放大镜：15×15 像素网格、坐标、颜色值和快捷键提示。
    /// 截图选区、编辑态悬停和取色器共用同一套绘制。
    /// </summary>
    internal static class ColorLoupe
    {
        private const int Grid = 15;
        private const int Cell = 11;
        private const int BoxSize = Grid * Cell;
        private const int InfoHeight = 86;

        private static readonly Color Accent = Color.FromArgb(30, 136, 229);
        private static readonly Font CoordFont = new Font("Consolas", 10.5f, FontStyle.Bold);
        private static readonly Font ColorFont = new Font("Consolas", 9f, FontStyle.Bold);
        private static readonly Font HintFont = new Font("Microsoft YaHei", 8f);

        public static string Format(Color c, bool rgb)
        {
            if (rgb)
                return "RGB(" + c.R + ", " + c.G + ", " + c.B + ")";
            return ScreenCapture.ToHex(c);
        }

        private static Rectangle Place(Point clientPoint, Size clientSize,
            int totalHeight, Rectangle avoid)
        {
            int[] xs = { clientPoint.X + 22, clientPoint.X - BoxSize - 22 };
            int[] ys = { clientPoint.Y + 22, clientPoint.Y - totalHeight - 22 };
            Rectangle safeAvoid = avoid.Width > 0 && avoid.Height > 0
                ? Rectangle.Inflate(avoid, 4, 4) : Rectangle.Empty;

            foreach (int y in ys)
            {
                foreach (int x in xs)
                {
                    Rectangle r = new Rectangle(x, y, BoxSize, totalHeight);
                    if (r.X < 4 || r.Y < 4 ||
                        r.Right > clientSize.Width - 4 ||
                        r.Bottom > clientSize.Height - 4)
                        continue;
                    if (safeAvoid.Width > 0 && r.IntersectsWith(safeAvoid))
                        continue;
                    return r;
                }
            }

            int cx = clientPoint.X + 22;
            int cy = clientPoint.Y + 22;
            if (cx + BoxSize + 4 > clientSize.Width) cx = clientPoint.X - BoxSize - 22;
            if (cy + totalHeight > clientSize.Height) cy = clientPoint.Y - totalHeight - 22;
            cx = Math.Max(4, Math.Min(cx, clientSize.Width - BoxSize - 4));
            cy = Math.Max(4, Math.Min(cy, clientSize.Height - totalHeight - 4));
            return new Rectangle(cx, cy, BoxSize, totalHeight);
        }

        public static Rectangle Damage(Point cursor, Size client, Rectangle avoid)
        {
            return Rectangle.Inflate(Place(cursor, client, BoxSize + 6 + InfoHeight, avoid), 4, 4);
        }

        /// <param name="source">屏幕或选区位图。</param>
        /// <param name="sourceOrigin">source 左上角对应的屏幕坐标。</param>
        /// <param name="screenPoint">当前光标对应的屏幕坐标。</param>
        /// <param name="clientPoint">当前光标在绘制目标上的坐标。</param>
        public static void Draw(Graphics g, Bitmap source, Point sourceOrigin,
            Point screenPoint, Point clientPoint, Size clientSize, bool rgb, Rectangle avoid)
        {
            int totalHeight = BoxSize + 6 + InfoHeight;
            Rectangle total = Place(clientPoint, clientSize, totalHeight, avoid);
            int x = total.X;
            int y = total.Y;

            Rectangle box = new Rectangle(x, y, BoxSize, BoxSize);
            // 直接放大有效像素；屏幕边缘超出的格子仍为黑色。
            g.FillRectangle(Brushes.Black, box);
            if (source != null)
            {
                int left = screenPoint.X - sourceOrigin.X - Grid / 2;
                int top = screenPoint.Y - sourceOrigin.Y - Grid / 2;
                Rectangle valid = Rectangle.Intersect(new Rectangle(left, top, Grid, Grid),
                    new Rectangle(Point.Empty, source.Size));
                if (valid.Width > 0 && valid.Height > 0)
                {
                    var target = new Rectangle(x + (valid.X - left) * Cell, y + (valid.Y - top) * Cell,
                        valid.Width * Cell, valid.Height * Cell);
                    GraphicsState state = g.Save();
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(source, target, valid, GraphicsUnit.Pixel);
                    g.Restore(state);
                }
            }

            g.DrawRectangle(Pens.Black, box);
            using (Pen accent = new Pen(Accent, 2))
                g.DrawRectangle(accent, Rectangle.Inflate(box, 2, 2));

            using (Pen gridPen = new Pen(Color.FromArgb(125, 100, 105, 115)))
            {
                for (int i = 1; i < Grid; i++)
                {
                    int gx = box.X + i * Cell;
                    int gy = box.Y + i * Cell;
                    g.DrawLine(gridPen, gx, box.Y, gx, box.Bottom);
                    g.DrawLine(gridPen, box.X, gy, box.Right, gy);
                }
            }

            int cx = box.X + BoxSize / 2;
            int cy = box.Y + BoxSize / 2;
            g.FillRectangle(Brushes.White, cx - Cell / 2, cy - Cell / 2, Cell, Cell);
            g.DrawRectangle(Pens.Black, cx - Cell / 2, cy - Cell / 2, Cell, Cell);
            using (Pen cross = new Pen(Color.FromArgb(225, Accent), 1f))
            {
                g.DrawLine(cross, cx - 9, cy, cx + 9, cy);
                g.DrawLine(cross, cx, cy - 9, cx, cy + 9);
            }

            Color current = Color.Black;
            if (source != null)
            {
                int sx = screenPoint.X - sourceOrigin.X;
                int sy = screenPoint.Y - sourceOrigin.Y;
                if (sx >= 0 && sy >= 0 && sx < source.Width && sy < source.Height)
                    current = source.GetPixel(sx, sy);
            }

            Rectangle info = new Rectangle(box.X, box.Bottom + 6, BoxSize, InfoHeight);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(235, 28, 30, 34)))
                g.FillRectangle(bg, info);
            using (Pen edge = new Pen(Color.FromArgb(90, 255, 255, 255)))
                g.DrawRectangle(edge, info);

            string coord = "(" + screenPoint.X + ", " + screenPoint.Y + ")";
            g.DrawString(coord, CoordFont, Brushes.White, info.X + 8, info.Y + 4);

            using (SolidBrush sw = new SolidBrush(current))
                g.FillRectangle(sw, info.X + 8, info.Y + 27, 18, 18);
            g.DrawRectangle(Pens.Gray, info.X + 8, info.Y + 27, 18, 18);
            g.DrawString(Format(current, rgb), ColorFont, Brushes.White,
                info.X + 32, info.Y + 26);

            using (SolidBrush hint = new SolidBrush(Color.FromArgb(172, 200, 200, 200)))
            {
                g.DrawString("按 C 复制颜色值", HintFont, hint, info.X + 8, info.Y + 50);
                g.DrawString("按 Shift 切换 RGB/HEX", HintFont, hint, info.X + 8, info.Y + 66);
            }
        }
    }
}
