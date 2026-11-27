using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;
using System.Windows.Forms;

namespace SnapPin
{
    internal enum CaptureMode
    {
        Rect,
        Scroll
    }

    /// <summary>全屏冻结画面上的选区遮罩，带放大镜、尺寸提示和八向手柄。</summary>
    internal sealed class CaptureOverlay : Form
    {
        private static readonly Color Accent = Color.FromArgb(30, 136, 229);

        private readonly Bitmap _screen;
        private readonly Rectangle _screenBounds;
        private readonly CaptureMode _mode;

        private Rectangle _sel = Rectangle.Empty;
        private Point _anchor;
        private Point _cursor;
        private bool _dragging;
        private bool _moving;
        private bool _resizing;
        private int _handle = -1;
        private Rectangle _dragRect;
        private Point _dragPoint;

        private IntPtr _hoverWnd;
        private Rectangle _hoverRect = Rectangle.Empty;
        private string _hoverTitle = "";
        private Rectangle _pendingHover = Rectangle.Empty;
        private Point _pendingPoint;

        private sealed class WinEntry
        {
            public IntPtr Handle;
            public Rectangle Rect;
            public string Title;
        }

        private readonly List<WinEntry> _windows = new List<WinEntry>();

        private readonly Font _badgeFont = new Font("Consolas", 9f, FontStyle.Bold);
        private readonly Font _tipFont = new Font("Microsoft YaHei", 9f);

        public bool Confirmed { get; private set; }
        public Rectangle SelectedScreenRect { get; private set; }
        public Bitmap SelectedBitmap { get; private set; }
        public CaptureMode Mode { get { return _mode; } }

        public CaptureOverlay(Bitmap screen, Rectangle screenBounds, CaptureMode mode)
        {
            _screen = screen;
            _screenBounds = screenBounds;
            _mode = mode;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = screenBounds;
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            Cursor = Cursors.Cross;
            DoubleBuffered = true;

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint, true);

            _cursor = NativeMethods.CursorPosition();
            _cursor = new Point(_cursor.X - screenBounds.X, _cursor.Y - screenBounds.Y);

            CollectWindows();
        }

        private void CollectWindows()
        {
            uint ownPid = (uint)Process.GetCurrentProcess().Id;

            NativeMethods.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!NativeMethods.IsWindowVisible(h)) return true;

                uint pid;
                NativeMethods.GetWindowThreadProcessId(h, out pid);
                if (pid == ownPid) return true;

                NativeMethods.RECT r;
                if (!NativeMethods.GetWindowRect(h, out r)) return true;

                int w = r.Right - r.Left;
                int hgt = r.Bottom - r.Top;
                if (w < 8 || hgt < 8) return true;

                StringBuilder cls = new StringBuilder(64);
                NativeMethods.GetClassName(h, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" ||
                    c == "Windows.UI.Core.CoreWindow" || c == "ForegroundStaging")
                    return true;

                Rectangle rect = Rectangle.FromLTRB(
                    r.Left - _screenBounds.X, r.Top - _screenBounds.Y,
                    r.Right - _screenBounds.X, r.Bottom - _screenBounds.Y);
                rect.Intersect(new Rectangle(0, 0, _screenBounds.Width, _screenBounds.Height));
                if (rect.Width < 8 || rect.Height < 8) return true;

                StringBuilder title = new StringBuilder(256);
                NativeMethods.GetWindowText(h, title, title.Capacity);

                _windows.Add(new WinEntry
                {
                    Handle = h,
                    Rect = rect,
                    Title = title.ToString()
                });
                return true;
            }, IntPtr.Zero);
        }

        private void UpdateHover(Point client)
        {
            if (_mode != CaptureMode.Rect || _sel.Width > 1)
            {
                if (_hoverRect != Rectangle.Empty)
                {
                    _hoverRect = Rectangle.Empty;
                    _hoverWnd = IntPtr.Zero;
                    _hoverTitle = "";
                }
                return;
            }

            Point screen = new Point(client.X + _screenBounds.X, client.Y + _screenBounds.Y);
            WinEntry best = null;
            long bestArea = long.MaxValue;

            foreach (WinEntry e in _windows)
            {
                if (!e.Rect.Contains(screen)) continue;
                long area = (long)e.Rect.Width * e.Rect.Height;
                if (area < bestArea)
                {
                    bestArea = area;
                    best = e;
                }
            }

            if (best == null)
            {
                _hoverRect = Rectangle.Empty;
                _hoverTitle = "";
                _hoverWnd = IntPtr.Zero;
            }
            else
            {
                _hoverRect = best.Rect;
                _hoverTitle = best.Title;
                _hoverWnd = best.Handle;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            BringToFront();
            Cursor = Cursors.Cross;
        }

        // ───────── 绘制 ─────────

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            if (_screen != null)
                g.DrawImageUnscaled(_screen, 0, 0);

            if (_sel.Width > 1 && _sel.Height > 1)
            {
                DrawDimAround(g);

                using (Pen pen = new Pen(Accent, 2f))
                    g.DrawRectangle(pen, _sel);

                DrawHandles(g);
                DrawBadge(g);
            }
            else
            {
                using (SolidBrush dim = new SolidBrush(Color.FromArgb(115, 0, 0, 0)))
                    g.FillRectangle(dim, ClientRectangle);

                if (_hoverRect.Width > 1 && _hoverRect.Height > 1)
                    DrawWindowHint(g);

                DrawTip(g);
            }

            using (Pen cross = new Pen(Color.FromArgb(170, 255, 255, 255)))
            {
                cross.DashStyle = DashStyle.Dash;
                cross.DashPattern = new float[] { 4f, 4f };
                g.DrawLine(cross, _cursor.X, 0, _cursor.X, ClientSize.Height);
                g.DrawLine(cross, 0, _cursor.Y, ClientSize.Width, _cursor.Y);
            }

            DrawMagnifier(g);
        }

        private void DrawDimAround(Graphics g)
        {
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(105, 0, 0, 0)))
            {
                g.FillRectangle(dim, 0, 0, ClientSize.Width, _sel.Top);
                g.FillRectangle(dim, 0, _sel.Bottom, ClientSize.Width, ClientSize.Height - _sel.Bottom);
                g.FillRectangle(dim, 0, _sel.Top, _sel.Left, _sel.Height);
                g.FillRectangle(dim, _sel.Right, _sel.Top, ClientSize.Width - _sel.Right, _sel.Height);
            }
        }

        private Rectangle[] Handles()
        {
            int s = 8;
            int cx = _sel.Left + _sel.Width / 2;
            int cy = _sel.Top + _sel.Height / 2;

            return new Rectangle[]
            {
                new Rectangle(_sel.Left - s / 2, _sel.Top - s / 2, s, s),
                new Rectangle(cx - s / 2, _sel.Top - s / 2, s, s),
                new Rectangle(_sel.Right - s / 2, _sel.Top - s / 2, s, s),
                new Rectangle(_sel.Right - s / 2, cy - s / 2, s, s),
                new Rectangle(_sel.Right - s / 2, _sel.Bottom - s / 2, s, s),
                new Rectangle(cx - s / 2, _sel.Bottom - s / 2, s, s),
                new Rectangle(_sel.Left - s / 2, _sel.Bottom - s / 2, s, s),
                new Rectangle(_sel.Left - s / 2, cy - s / 2, s, s)
            };
        }

        private void DrawHandles(Graphics g)
        {
            Rectangle[] hs = Handles();
            using (SolidBrush b = new SolidBrush(Color.White))
            using (Pen p = new Pen(Accent, 1.4f))
            {
                foreach (Rectangle h in hs)
                {
                    g.FillRectangle(b, h);
                    g.DrawRectangle(p, h);
                }
            }
        }

        private void DrawBadge(Graphics g)
        {
            string text = string.Format("{0} × {1}", _sel.Width, _sel.Height);
            SizeF size = g.MeasureString(text, _badgeFont);
            int w = (int)size.Width + 12;
            int h = (int)size.Height + 6;

            int x = _sel.Left;
            int y = _sel.Top - h - 6;
            if (y < 2) y = _sel.Top + 6;
            if (x + w > ClientSize.Width) x = ClientSize.Width - w - 2;
            if (x < 2) x = 2;

            Rectangle box = new Rectangle(x, y, w, h);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(190, 20, 20, 20)))
                g.FillRectangle(bg, box);
            using (SolidBrush fg = new SolidBrush(Color.White))
                g.DrawString(text, _badgeFont, fg, x + 6, y + 3);
        }

        private void DrawTip(Graphics g)
        {
            string tip = _mode == CaptureMode.Scroll
                ? "拖动选择要滚动截取的区域 · Enter 开始 · 右键/Esc 取消"
                : "拖动选择区域 · 双击或 Enter 完成 · 右键/Esc 取消";

            SizeF size = g.MeasureString(tip, _tipFont);
            int w = (int)size.Width + 24;
            int h = (int)size.Height + 14;
            int x = (ClientSize.Width - w) / 2;
            int y = 28;

            Rectangle box = new Rectangle(x, y, w, h);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(200, 20, 20, 20)))
                g.FillRectangle(bg, box);
            using (Pen p = new Pen(Color.FromArgb(90, 255, 255, 255)))
                g.DrawRectangle(p, box);
            using (SolidBrush fg = new SolidBrush(Color.White))
                g.DrawString(tip, _tipFont, fg, x + 12, y + 7);
        }

        private void DrawWindowHint(Graphics g)
        {
            using (Pen p = new Pen(Accent, 2f))
                g.DrawRectangle(p, _hoverRect);

            string text = (_hoverTitle.Length > 0 ? _hoverTitle + "   " : "") +
                          _hoverRect.Width + " × " + _hoverRect.Height;
            SizeF sz = g.MeasureString(text, _tipFont);
            int w = (int)sz.Width + 16;
            int h = (int)sz.Height + 10;
            int x = _hoverRect.X + 6;
            int y = _hoverRect.Y - h - 8;
            if (y < 4) y = _hoverRect.Y + 6;
            if (x + w > ClientSize.Width) x = ClientSize.Width - w - 4;

            Rectangle box = new Rectangle(x, y, w, h);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(220, 20, 20, 20)))
                g.FillRectangle(bg, box);
            g.DrawString(text, _tipFont, Brushes.White, x + 8, y + 5);
        }

        private void DrawMagnifier(Graphics g)
        {
            const int boxSize = 148;
            const int zoom = 7;
            int srcSize = boxSize / zoom;

            int x = _cursor.X + 22;
            if (x + boxSize + 4 > ClientSize.Width) x = _cursor.X - boxSize - 22;
            int y = _cursor.Y + 22;
            if (y + boxSize + 30 > ClientSize.Height) y = _cursor.Y - boxSize - 30;
            x = Math.Max(4, Math.Min(x, ClientSize.Width - boxSize - 4));
            y = Math.Max(4, Math.Min(y, ClientSize.Height - boxSize - 4));

            Rectangle src = new Rectangle(_cursor.X - srcSize / 2, _cursor.Y - srcSize / 2, srcSize, srcSize);
            Rectangle dst = new Rectangle(x, y, boxSize, boxSize);

            if (_screen != null)
                g.DrawImage(_screen, dst, src, GraphicsUnit.Pixel);

            using (Pen border = new Pen(Color.FromArgb(220, 255, 255, 255), 1f))
                g.DrawRectangle(border, dst);

            int crossX = x + boxSize / 2;
            int crossY = y + boxSize / 2;
            using (Pen p = new Pen(Accent, 1f))
            {
                g.DrawLine(p, crossX - 8, crossY, crossX + 8, crossY);
                g.DrawLine(p, crossX, crossY - 8, crossX, crossY + 8);
                g.DrawRectangle(p, crossX - zoom / 2 - 1, crossY - zoom / 2 - 1, zoom + 2, zoom + 2);
            }

            Color c = Color.Black;
            int sx = _cursor.X, sy = _cursor.Y;
            if (_screen != null && sx >= 0 && sy >= 0 && sx < _screen.Width && sy < _screen.Height)
                c = _screen.GetPixel(sx, sy);

            string info = string.Format("{0},{1}  {2}", _screenBounds.X + sx, _screenBounds.Y + sy,
                ScreenCapture.ToHex(c));

            Rectangle infoBox = new Rectangle(x, y + boxSize, boxSize, 22);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(220, 20, 20, 20)))
                g.FillRectangle(bg, infoBox);
            using (SolidBrush fg = new SolidBrush(Color.White))
                g.DrawString(info, _badgeFont, fg, infoBox.X + 4, infoBox.Y + 3);
            using (SolidBrush swatch = new SolidBrush(c))
                g.FillRectangle(swatch, infoBox.Right - 18, infoBox.Y + 4, 14, 14);
        }

        // ───────── 交互 ─────────

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _cursor = e.Location;

            if (e.Button == MouseButtons.Right)
            {
                if (_sel.Width > 1)
                {
                    _sel = Rectangle.Empty;
                    Invalidate();
                }
                else
                {
                    Close();
                }
                return;
            }

            if (e.Button != MouseButtons.Left) return;

            _pendingHover = (_sel.Width <= 1 && _mode == CaptureMode.Rect)
                ? _hoverRect
                : Rectangle.Empty;
            _pendingPoint = e.Location;

            if (_sel.Width > 1)
            {
                int hit = HitHandle(e.Location);
                if (hit >= 0)
                {
                    _resizing = true;
                    _handle = hit;
                    _dragRect = _sel;
                    _dragPoint = e.Location;
                    return;
                }
                if (_sel.Contains(e.Location))
                {
                    _moving = true;
                    _dragRect = _sel;
                    _dragPoint = e.Location;
                    return;
                }
            }

            _dragging = true;
            _anchor = e.Location;
            _sel = new Rectangle(e.Location, Size.Empty);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _cursor = e.Location;

            if (_dragging)
            {
                _sel = Normalize(_anchor, e.Location);
            }
            else if (_moving)
            {
                int dx = e.X - _dragPoint.X;
                int dy = e.Y - _dragPoint.Y;
                _sel = new Rectangle(_dragRect.X + dx, _dragRect.Y + dy, _dragRect.Width, _dragRect.Height);
            }
            else if (_resizing)
            {
                _sel = ResizeRect(_dragRect, _handle, e.Location.X - _dragPoint.X, e.Location.Y - _dragPoint.Y);
            }
            else
            {
                UpdateCursor(e.Location);
                UpdateHover(e.Location);
            }

            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);

            if (_dragging)
            {
                _dragging = false;

                int dx = Math.Abs(e.X - _pendingPoint.X);
                int dy = Math.Abs(e.Y - _pendingPoint.Y);
                if (_pendingHover.Width > 1 && dx < 4 && dy < 4)
                {
                    _sel = _pendingHover;
                }
                else
                {
                    _sel = Normalize(_anchor, e.Location);
                    if (_sel.Width < 3 || _sel.Height < 3)
                        _sel = Rectangle.Empty;
                }
            }

            _pendingHover = Rectangle.Empty;

            _moving = false;
            _resizing = false;
            _handle = -1;
            Invalidate();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left && _sel.Contains(e.Location))
                Confirm();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                Close();
            }
            else if (e.KeyCode == Keys.Enter)
            {
                Confirm();
            }
        }

        private void UpdateCursor(Point p)
        {
            if (_sel.Width > 1)
            {
                int hit = HitHandle(p);
                if (hit >= 0)
                {
                    switch (hit)
                    {
                        case 0: case 4: Cursor = Cursors.SizeNWSE; return;
                        case 2: case 6: Cursor = Cursors.SizeNESW; return;
                        case 1: case 5: Cursor = Cursors.SizeNS; return;
                        case 3: case 7: Cursor = Cursors.SizeWE; return;
                    }
                }
                if (_sel.Contains(p))
                {
                    Cursor = Cursors.SizeAll;
                    return;
                }
            }
            Cursor = Cursors.Cross;
        }

        private int HitHandle(Point p)
        {
            Rectangle[] hs = Handles();
            for (int i = 0; i < hs.Length; i++)
            {
                Rectangle r = hs[i];
                r.Inflate(2, 2);
                if (r.Contains(p)) return i;
            }
            return -1;
        }

        private static Rectangle Normalize(Point a, Point b)
        {
            return new Rectangle(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
                Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        }

        private static Rectangle ResizeRect(Rectangle r, int handle, int dx, int dy)
        {
            int left = r.Left, top = r.Top, right = r.Right, bottom = r.Bottom;

            switch (handle)
            {
                case 0: left += dx; top += dy; break;
                case 1: top += dy; break;
                case 2: right += dx; top += dy; break;
                case 3: right += dx; break;
                case 4: right += dx; bottom += dy; break;
                case 5: bottom += dy; break;
                case 6: left += dx; bottom += dy; break;
                case 7: left += dx; break;
            }

            if (right - left < 2) right = left + 2;
            if (bottom - top < 2) bottom = top + 2;

            return new Rectangle(left, top, right - left, bottom - top);
        }

        private void Confirm()
        {
            Rectangle r = _sel;
            r.Intersect(new Rectangle(0, 0, _screen.Width, _screen.Height));
            if (r.Width < 2 || r.Height < 2) return;

            SelectedBitmap = _screen.Clone(r, PixelFormat.Format32bppArgb);
            SelectedScreenRect = new Rectangle(r.X + _screenBounds.X, r.Y + _screenBounds.Y,
                r.Width, r.Height);
            Confirmed = true;
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_badgeFont != null) _badgeFont.Dispose();
                if (_tipFont != null) _tipFont.Dispose();
                if (_screen != null) _screen.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
