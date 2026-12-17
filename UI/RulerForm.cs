using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>屏幕标尺：拖动测量像素距离/矩形尺寸，带刻度参考线。</summary>
    internal sealed class RulerForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(30, 136, 229);
        private static readonly Font BadgeFont = new Font("Consolas", 11f, FontStyle.Bold);
        private static readonly Font UiFont = new Font("Microsoft YaHei", 9f);
        private static readonly Font TickFont = new Font("Consolas", 7.5f);

        private readonly Bitmap _screen;

        private Point _start;
        private Point _end;
        private bool _hasMeasure;
        private bool _dragging;

        public RulerForm(Bitmap screen, Rectangle bounds)
        {
            _screen = screen;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            TopMost = true;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            Cursor = Cursors.Cross;
            BackColor = Color.Black;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right)
            {
                _hasMeasure = false;
                Invalidate();
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            _start = e.Location;
            _end = e.Location;
            _hasMeasure = true;
            _dragging = true;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging) return;
            _end = e.Location;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
            _end = e.Location;
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) Close();
            if (e.KeyCode == Keys.ShiftKey) Invalidate();
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (e.KeyCode == Keys.ShiftKey) Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.DrawImageUnscaled(_screen, 0, 0);

            using (SolidBrush dim = new SolidBrush(Color.FromArgb(48, 0, 0, 0)))
                g.FillRectangle(dim, ClientRectangle);

            DrawTicks(g);

            if (_hasMeasure && (_start != _end))
            {
                int dx = _end.X - _start.X;
                int dy = _end.Y - _start.Y;
                int w = Math.Abs(dx);
                int h = Math.Abs(dy);

                Rectangle r = Rectangle.FromLTRB(
                    Math.Min(_start.X, _end.X), Math.Min(_start.Y, _end.Y),
                    Math.Max(_start.X, _end.X), Math.Max(_start.Y, _end.Y));

                bool shift = (ModifierKeys & Keys.Shift) == Keys.Shift;

                using (Pen fillPen = new Pen(Color.FromArgb(160, Accent), 1))
                    g.DrawRectangle(fillPen, r);
                using (SolidBrush area = new SolidBrush(Color.FromArgb(26, Accent)))
                    g.FillRectangle(area, r);

                if (!shift)
                {
                    using (Pen cross = new Pen(Color.FromArgb(120, Accent)))
                        g.DrawRectangle(cross, r);
                }

                int lineLen = (int)Math.Round(Math.Sqrt(dx * dx + dy * dy));
                double angle = Math.Atan2(dy, dx) * 180 / Math.PI;
                if (angle < 0) angle += 360;

                string main;
                string sub;
                if (shift)
                {
                    main = lineLen + " px";
                    sub = string.Format(System.Globalization.CultureInfo.CurrentCulture, "角度 {0:F0}°", angle);
                }
                else
                {
                    main = w + " × " + h + " px";
                    sub = string.Format(System.Globalization.CultureInfo.CurrentCulture, "对角线 {0} px · {1:F0}°", lineLen, angle);
                }

                using (Pen line = new Pen(Accent, 2))
                    g.DrawLine(line, _start, _end);

                SizeF ms = g.MeasureString(main, BadgeFont);
                SizeF ss = g.MeasureString(sub, UiFont);
                int bw = (int)Math.Max(ms.Width, ss.Width) + 20;
                int bh = 46;
                int bx = _end.X + 16;
                int by = _end.Y + 16;
                if (bx + bw > ClientSize.Width) bx = _end.X - bw - 16;
                if (by + bh > ClientSize.Height) by = _end.Y - bh - 16;

                Rectangle badge = new Rectangle(bx, by, bw, bh);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(235, 28, 30, 34)))
                    g.FillRectangle(b, badge);
                using (Pen p = new Pen(Color.FromArgb(90, 255, 255, 255)))
                    g.DrawRectangle(p, badge);
                g.DrawString(main, BadgeFont, Brushes.White, bx + 10, by + 3);
                using (var detail = new SolidBrush(Color.FromArgb(170, 200, 200, 200)))
                    g.DrawString(sub, UiFont, detail, bx + 10, by + 25);
                using (var origin = new SolidBrush(Color.FromArgb(150, 200, 200, 200)))
                    g.DrawString("起点 " + _start.X + "," + _start.Y, UiFont, origin,
                        _start.X + 8, _start.Y - 20);
            }

            string tip = "拖动测量 · Shift 测单线 · 右键重测 · Esc 退出";
            SizeF ts = g.MeasureString(tip, UiFont);
            Rectangle tipBox = new Rectangle(
                (ClientSize.Width - (int)ts.Width) / 2 - 12, 16, (int)ts.Width + 24, 30);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(230, 28, 30, 34)))
                g.FillRectangle(b, tipBox);
            g.DrawString(tip, UiFont, Brushes.White, tipBox.X + 12, tipBox.Y + 7);
        }

        private void DrawTicks(Graphics g)
        {
            const int step = 50;
            using (Pen tick = new Pen(Color.FromArgb(120, 160, 160, 160), 1))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(170, 200, 200, 200)))
            {
                for (int x = 0; x < ClientSize.Width; x += step)
                {
                    int len = (x % 100 == 0) ? 12 : 6;
                    g.DrawLine(tick, x, 0, x, len);
                    if (x % 100 == 0) g.DrawString(x.ToString(System.Globalization.CultureInfo.CurrentCulture), TickFont, text, x + 2, 12);
                }
                for (int y = 0; y < ClientSize.Height; y += step)
                {
                    int len = (y % 100 == 0) ? 12 : 6;
                    g.DrawLine(tick, 0, y, len, y);
                    if (y % 100 == 0) g.DrawString(y.ToString(System.Globalization.CultureInfo.CurrentCulture), TickFont, text, 14, y + 2);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _screen.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
