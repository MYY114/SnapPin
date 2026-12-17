using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>跟随鼠标的屏幕放大镜：滚轮变倍、单击复制色值、双击固定位置。</summary>
    internal sealed class MagnifierForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(30, 136, 229);
        private static readonly Font HexFont = new Font("Consolas", 10.5f, FontStyle.Bold);
        private static readonly Font SmallFont = new Font("Microsoft YaHei", 8.5f);

        private const int ViewSize = 236;
        private const int InfoHeight = 34;
        private const int Offset = 40;

        private readonly Timer _timer = new Timer();

        private Bitmap _frame;
        private int _zoom = 6;
        private bool _pinned;
        private Color _lastColor;

        public MagnifierForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(ViewSize, ViewSize + InfoHeight);
            TopMost = true;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(24, 25, 28);
            Cursor = Cursors.Cross;

            PositionNearCursor();

            _timer.Interval = 55;
            _timer.Tick += delegate { RefreshFrame(); };
            _timer.Start();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            RefreshFrame();
        }

        private void PositionNearCursor()
        {
            Point p = Cursor.Position;
            Rectangle wa = Screen.FromPoint(p).WorkingArea;

            int x = p.X + Offset;
            int y = p.Y + Offset;
            if (x + Width > wa.Right) x = p.X - Width - 8;
            if (y + Height > wa.Bottom) y = p.Y - Height - 8;
            if (x < wa.Left) x = wa.Left;
            if (y < wa.Top) y = wa.Top;
            Location = new Point(x, y);
        }

        private void RefreshFrame()
        {
            if (_pinned) return;

            Point cursor = Cursor.Position;

            int srcSize = Math.Max(6, ViewSize / _zoom);
            Rectangle src = new Rectangle(
                cursor.X - srcSize / 2, cursor.Y - srcSize / 2, srcSize, srcSize);

            try
            {
                if (_frame == null || _frame.Size != src.Size)
                {
                    Bitmap next = ScreenCapture.Capture(src);
                    _frame?.Dispose();
                    _frame = next;
                }
                else ScreenCapture.CopyTo(_frame, src.Location, false);
                _lastColor = _frame.GetPixel(srcSize / 2, srcSize / 2);
            }
            catch
            {
                return;
            }

            PositionNearCursor();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Color.FromArgb(24, 25, 28));

            if (_frame != null)
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(_frame, new Rectangle(0, 0, ViewSize, ViewSize));

                int cx = ViewSize / 2;
                int cy = ViewSize / 2;
                using (Pen white = new Pen(Color.FromArgb(220, 255, 255, 255), 1))
                using (Pen accent = new Pen(Accent, 1))
                {
                    g.DrawLine(white, cx - 14, cy, cx + 14, cy);
                    g.DrawLine(white, cx, cy - 14, cx, cy + 14);
                    g.DrawRectangle(accent, cx - _zoom / 2 - 1, cy - _zoom / 2 - 1, _zoom + 1, _zoom + 1);
                }
            }

            using (SolidBrush info = new SolidBrush(Color.FromArgb(38, 40, 44)))
                g.FillRectangle(info, 0, ViewSize, ClientSize.Width, InfoHeight);

            using (SolidBrush sw = new SolidBrush(_lastColor))
                g.FillRectangle(sw, 8, ViewSize + 7, 28, 20);

            g.DrawString(ScreenCapture.ToHex(_lastColor), HexFont, Brushes.White, 42, ViewSize + 6);
            using (var rgb = new SolidBrush(Color.FromArgb(150, 200, 200, 200)))
                g.DrawString("R" + _lastColor.R + " G" + _lastColor.G + " B" + _lastColor.B,
                    SmallFont, rgb, 42, ViewSize + 19);
            using (var zoom = new SolidBrush(Color.FromArgb(160, 160, 166)))
                g.DrawString(_zoom + "×" + (_pinned ? " · 已固定" : ""),
                    SmallFont, zoom, ViewSize - 68, ViewSize + 10);

            using (Pen border = new Pen(Accent, 1))
                g.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);

            using (SolidBrush closeBg = new SolidBrush(Color.FromArgb(160, 0, 0, 0)))
                g.FillRectangle(closeBg, ClientSize.Width - 22, 2, 20, 20);
            g.DrawString("×", SmallFont, Brushes.White, ClientSize.Width - 18, 3);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int z = _zoom + (e.Delta > 0 ? 1 : -1);
            _zoom = Math.Max(3, Math.Min(16, z));
            RefreshFrame();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            if (e.X >= ClientSize.Width - 24 && e.Y <= 24)
            {
                Close();
                return;
            }

            if (e.Button == MouseButtons.Right)
            {
                try { Clipboard.SetText(ScreenCapture.ToHex(_lastColor)); } catch { }
                return;
            }

            if (e.Button == MouseButtons.Left)
            {
                try { Clipboard.SetText(ScreenCapture.ToHex(_lastColor)); } catch { }
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            _pinned = !_pinned;
            _timer.Enabled = !_pinned;
            if (!_pinned) RefreshFrame();
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                if (_frame != null) _frame.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
