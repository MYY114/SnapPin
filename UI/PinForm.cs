using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>置顶贴图窗口：拖动、滚轮缩放、Ctrl+滚轮调透明度、右键菜单、双击关闭。</summary>
    internal sealed class PinForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(30, 136, 229);

        private readonly Bitmap _bmp;
        private double _scale = 1.0;
        private double _opacity = 1.0;

        private bool _dragging;
        private bool _resizing;
        private Point _dragPoint;
        private Size _dragSize;

        public PinForm(Bitmap image)
        {
            _bmp = image;

            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            KeyPreview = true;
            BackColor = Color.FromArgb(32, 34, 38);
            Text = "SnapPin 贴图";

            AppSettings cfg = AppSettings.Current;
            _opacity = Math.Max(0.2, Math.Min(1.0, cfg.PinOpacity / 100.0));

            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            double fit = Math.Min(1.0, Math.Min((wa.Width * 0.8) / _bmp.Width, (wa.Height * 0.8) / _bmp.Height));
            if (fit < 0.15) fit = 0.15;
            _scale = fit;

            ApplyScale();

            Point cursor = Cursor.Position;
            int x = cursor.X + 24;
            int y = cursor.Y + 24;
            if (x + Width > wa.Right) x = wa.Right - Width;
            if (y + Height > wa.Bottom) y = wa.Bottom - Height;
            if (x < wa.Left) x = wa.Left;
            if (y < wa.Top) y = wa.Top;
            Location = new Point(x, y);

            BuildMenu();
        }

        private void BuildMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = new Font("Microsoft YaHei", 9f);

            ToolStripMenuItem copy = new ToolStripMenuItem("复制到剪贴板");
            copy.Click += delegate { CopyImage(); };
            menu.Items.Add(copy);

            ToolStripMenuItem save = new ToolStripMenuItem("另存为…");
            save.Click += delegate { SaveImage(); };
            menu.Items.Add(save);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem reset = new ToolStripMenuItem("恢复 100% 大小");
            reset.Click += delegate
            {
                _scale = 1.0;
                ApplyScale();
            };
            menu.Items.Add(reset);

            ToolStripMenuItem opacity = new ToolStripMenuItem("不透明度 100%");
            opacity.Click += delegate
            {
                _opacity = _opacity >= 0.99 ? 0.75 : 1.0;
                Opacity = _opacity;
                opacity.Text = "不透明度 " + (int)Math.Round(_opacity * 100) + "%";
            };
            menu.Items.Add(opacity);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem close = new ToolStripMenuItem("关闭贴图");
            close.Click += delegate { Close(); };
            menu.Items.Add(close);

            ContextMenuStrip = menu;
        }

        private void ApplyScale()
        {
            int w = Math.Max(16, (int)Math.Round(_bmp.Width * _scale));
            int h = Math.Max(16, (int)Math.Round(_bmp.Height * _scale));
            ClientSize = new Size(w + 2, h + 2);
            Opacity = _opacity;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.InterpolationMode = _scale < 1.0
                ? System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic
                : System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            g.DrawImage(_bmp, new Rectangle(1, 1, ClientSize.Width - 2, ClientSize.Height - 2));

            using (Pen p = new Pen(Accent, 1f))
                g.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            if (e.X >= ClientSize.Width - 18 && e.Y >= ClientSize.Height - 18)
            {
                _resizing = true;
                _dragPoint = e.Location;
                _dragSize = ClientSize;
                return;
            }

            _dragging = true;
            _dragPoint = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (_resizing)
            {
                int w = Math.Max(24, _dragSize.Width + (e.X - _dragPoint.X));
                _scale = (double)w / _bmp.Width;
                if (_scale < 0.05) _scale = 0.05;
                if (_scale > 8.0) _scale = 8.0;
                ApplyScale();
            }
            else if (_dragging)
            {
                Location = new Point(Location.X + e.X - _dragPoint.X, Location.Y + e.Y - _dragPoint.Y);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
            _resizing = false;
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left) Close();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);

            if (ModifierKeys == Keys.Control)
            {
                _opacity += e.Delta > 0 ? 0.06 : -0.06;
                _opacity = Math.Max(0.2, Math.Min(1.0, _opacity));
                Opacity = _opacity;
                return;
            }

            double step = e.Delta > 0 ? 1.1 : 0.9;
            _scale = Math.Max(0.05, Math.Min(8.0, _scale * step));
            ApplyScale();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) Close();
            else if (e.Control && e.KeyCode == Keys.C) CopyImage();
        }

        private void CopyImage()
        {
            try
            {
                Clipboard.SetImage(new Bitmap(_bmp));
            }
            catch (Exception ex)
            {
                MessageBox.Show("复制失败：" + ex.Message, "SnapPin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void SaveImage()
        {
            AppSettings cfg = AppSettings.Current;
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.InitialDirectory = cfg.EnsureSaveDir();
                dlg.FileName = "SnapPin_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
                dlg.Filter = "PNG 图片|*.png|JPEG 图片|*.jpg";
                if (dlg.ShowDialog() != DialogResult.OK) return;

                try
                {
                    ImageFormat fmt = ImageFormat.Png;
                    string ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
                    if (ext == ".jpg" || ext == ".jpeg") fmt = ImageFormat.Jpeg;
                    _bmp.Save(dlg.FileName, fmt);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("保存失败：" + ex.Message, "SnapPin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _bmp != null) _bmp.Dispose();
            base.Dispose(disposing);
        }
    }
}
