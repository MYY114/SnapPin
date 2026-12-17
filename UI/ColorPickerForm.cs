using System;
using System.Drawing;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>全屏取色器：放大镜取色、实时色值预览，点击即复制。</summary>
    internal sealed class ColorPickerForm : Form
    {
        private readonly Bitmap _screen;
        private readonly bool _ownsScreen;
        private readonly Rectangle _bounds;
        private readonly Timer _closeTimer = new Timer();

        private Point _cursor;
        private string _feedback;
        private static bool RgbMode { get { return (ModifierKeys & Keys.Shift) == Keys.Shift; } }

        public ColorPickerForm(Bitmap screen, Rectangle bounds, bool ownsScreen = true)
        {
            _ownsScreen = ownsScreen;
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
            Invalidate(ColorLoupe.Damage(_cursor, ClientSize, Rectangle.Empty));
            _cursor = e.Location;
            Invalidate(ColorLoupe.Damage(_cursor, ClientSize, Rectangle.Empty));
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

            CopyColor();
        }

        private void CopyColor()
        {
            string text = ColorLoupe.Format(Sample(_cursor), RgbMode);
            _closeTimer.Stop();
            try
            {
                Clipboard.SetText(text);
                _feedback = "已复制 " + text;
                _closeTimer.Start();
            }
            catch (Exception)
            {
                _feedback = "剪贴板忙，请按 C 重试";
            }
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.F4)
            {
                Close();
            }
            else if (e.KeyCode == Keys.ShiftKey)
            {
                Invalidate();
            }
            else if (e.KeyCode == Keys.C && !e.Control && !e.Alt)
            {
                CopyColor();
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (e.KeyCode == Keys.ShiftKey) Invalidate();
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

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.DrawImageUnscaled(_screen, 0, 0);

            using (SolidBrush dim = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                g.FillRectangle(dim, ClientRectangle);

            ColorLoupe.Draw(g, _screen, _bounds.Location,
                new Point(_bounds.X + _cursor.X, _bounds.Y + _cursor.Y),
                _cursor, ClientSize, RgbMode, Rectangle.Empty);
            if (_feedback != null)
            {
                var message = new Rectangle((ClientSize.Width - 240) / 2, 24, 240, 32);
                g.FillRectangle(Brushes.Black, message);
                TextRenderer.DrawText(g, _feedback, Font, message, Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _closeTimer.Dispose();
                if (_ownsScreen) _screen.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
