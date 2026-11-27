using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>全屏取色器：放大镜取色、实时色值预览，点击即复制。</summary>
    internal sealed class ColorPickerForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(30, 136, 229);
        private static readonly Font UiFont = new Font("Microsoft YaHei", 9f);
        private static readonly Font HexFont = new Font("Consolas", 12f, FontStyle.Bold);
        private static readonly Font SmallFont = new Font("Consolas", 9f);

        private readonly Bitmap _screen;
        private readonly Rectangle _bounds;
        private readonly Timer _closeTimer = new Timer();

        private Point _cursor;
        private int _format; // 0=HEX 1=RGB 2=HSL
        private string _copied;

        public ColorPickerForm(Bitmap screen, Rectangle bounds)
        {
            _screen = screen;
            _bounds = bounds;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            TopMost = true;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            Cursor = Cursors.Cross;
            BackColor = Color.Black;

            _closeTimer.Interval = 900;
            _closeTimer.Tick += delegate
            {
                _closeTimer.Stop();
                Close();
            };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            _cursor = PointToClient(Cursor.Position);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _cursor = e.Location;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _cursor = e.Location;

            if (e.Button == MouseButtons.Right)
            {
                Close();
                return;
            }

            if (e.Button != MouseButtons.Left) return;

            Color c = Sample(e.Location);
            string text = FormatColor(c);
            try { Clipboard.SetText(text); } catch { }
            _copied = text;
            Invalidate();
            _closeTimer.Start();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                Close();
            }
            else if (e.KeyCode == Keys.Space)
            {
                _format = (_format + 1) % 3;
                Invalidate();
            }
            else if (e.KeyCode == Keys.C)
            {
                Color c = Sample(_cursor);
                string text = FormatColor(c);
                try { Clipboard.SetText(text); } catch { }
                _copied = text;
                Invalidate();
                _closeTimer.Start();
            }
        }

        private Color Sample(Point client)
        {
            int x = client.X;
            int y = client.Y;
            if (x < 0) x = 0;
            if (y < 0) y = 0;
            if (x >= _screen.Width) x = _screen.Width - 1;
            if (y >= _screen.Height) y = _screen.Height - 1;
            return _screen.GetPixel(x, y);
        }

        private string FormatColor(Color c)
        {
            if (_format == 1)
                return "RGB(" + c.R + ", " + c.G + ", " + c.B + ")";
            if (_format == 2)
            {
                double h, s, l;
                RgbToHsl(c, out h, out s, out l);
                return string.Format("HSL({0:F0}, {1:F0}%, {2:F0}%)", h, s * 100, l * 100);
            }
            return ScreenCapture.ToHex(c);
        }

        private static void RgbToHsl(Color c, out double h, out double s, out double l)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            l = (max + min) / 2.0;
            if (max == min) { h = 0; s = 0; return; }

            double d = max - min;
            s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h *= 60;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.DrawImage(_screen, 0, 0);

            using (SolidBrush dim = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                g.FillRectangle(dim, ClientRectangle);

            Color current = Sample(_cursor);

            const int cell = 11;
            const int grid = 15;
            const int loupe = cell * grid;

            Point lp = new Point(_cursor.X + 26, _cursor.Y + 26);
            if (lp.X + loupe > ClientSize.Width) lp.X = _cursor.X - loupe - 26;
            if (lp.Y + loupe + 74 > ClientSize.Height) lp.Y = _cursor.Y - loupe - 74;

            Rectangle box = new Rectangle(lp.X, lp.Y, loupe, loupe);

            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            Rectangle src = new Rectangle(
                _cursor.X - grid / 2, _cursor.Y - grid / 2, grid, grid);
            g.DrawImage(_screen, box, src, GraphicsUnit.Pixel);

            g.DrawRectangle(Pens.Black, box);
            using (Pen accent = new Pen(Accent, 2))
                g.DrawRectangle(accent, Rectangle.Inflate(box, 2, 2));

            using (Pen gridPen = new Pen(Color.FromArgb(70, 255, 255, 255)))
            {
                for (int i = 1; i < grid; i++)
                {
                    int x = box.X + i * cell;
                    int y = box.Y + i * cell;
                    g.DrawLine(gridPen, x, box.Y, x, box.Bottom);
                    g.DrawLine(gridPen, box.X, y, box.Right, y);
                }
            }

            int cx = box.X + box.Width / 2;
            int cy = box.Y + box.Height / 2;
            g.DrawRectangle(Pens.White, cx - cell, cy - cell, cell * 2, cell * 2);

            // 信息面板
            Rectangle info = new Rectangle(box.X, box.Bottom + 6, loupe, 64);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 28, 30, 34)))
                g.FillRectangle(b, info);
            using (Pen p = new Pen(Color.FromArgb(80, 255, 255, 255)))
                g.DrawRectangle(p, info);

            using (SolidBrush sw = new SolidBrush(current))
                g.FillRectangle(sw, info.X + 8, info.Y + 8, 40, 40);
            g.DrawRectangle(Pens.Gray, info.X + 8, info.Y + 8, 40, 40);

            g.DrawString(_copied ?? FormatColor(current), HexFont, Brushes.White,
                info.X + 56, info.Y + 6);
            string sub = string.Format("R {0}  G {1}  B {2}", current.R, current.G, current.B);
            g.DrawString(sub, SmallFont, new SolidBrush(Color.FromArgb(170, 200, 200, 200)),
                info.X + 56, info.Y + 30);
            g.DrawString("左键复制 · 空格切换格式 · Esc 退出", UiFont,
                new SolidBrush(Color.FromArgb(150, 200, 200, 200)), info.X + 8, info.Y + 44);

            // 十字线
            using (Pen cross = new Pen(Color.FromArgb(220, 255, 80, 80)))
            {
                g.DrawLine(cross, _cursor.X - 12, _cursor.Y, _cursor.X + 12, _cursor.Y);
                g.DrawLine(cross, _cursor.X, _cursor.Y - 12, _cursor.X, _cursor.Y + 12);
            }

            string tip = "移动鼠标取色，单击复制";
            SizeF sz = g.MeasureString(tip, UiFont);
            Rectangle badge = new Rectangle(
                (ClientSize.Width - (int)sz.Width) / 2 - 12, 18, (int)sz.Width + 24, 30);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 28, 30, 34)))
                g.FillRectangle(b, badge);
            g.DrawString(tip, UiFont, Brushes.White, badge.X + 12, badge.Y + 7);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _closeTimer.Dispose();
                _screen.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
