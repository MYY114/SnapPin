using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>置顶贴图窗口：拖动、滚轮缩放、Ctrl+滚轮调透明度、右键菜单、双击关闭。</summary>
    internal sealed partial class PinForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(30, 136, 229);
        private static readonly List<PinForm> OpenPins = new List<PinForm>();

        private Bitmap _bmp;
        private double _scale = 1.0;
        private double _opacity = 1.0;
        private bool _clickThrough;
        private ToolStripMenuItem _throughItem;

        private bool _dragging;
        private bool _resizing;
        private Point _dragPoint;
        private Size _dragSize;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                if (_clickThrough || _opacity < 0.999)
                    cp.ExStyle |= NativeMethods.WS_EX_LAYERED;
                if (_clickThrough)
                    cp.ExStyle |= NativeMethods.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        public PinForm(Bitmap image)
            : this(image, null)
        {
        }

        public PinForm(Bitmap image, Rectangle? screenRect)
        {
            _bmp = image;

            FormBorderStyle = FormBorderStyle.None;
            TopMost = AppSettings.Current.PinTopMost;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            KeyPreview = true;
            BackColor = Color.FromArgb(32, 34, 38);
            Text = "SnapPin 贴图";

            AppSettings cfg = AppSettings.Current;
            _opacity = Math.Max(0.2, Math.Min(1.0, cfg.PinOpacity / 100.0));

            if (screenRect.HasValue)
            {
                // 从截图工具条点“贴图”时，贴图必须回到原来的选区位置，而不是鼠标右下角。
                _scale = 1.0;
                ApplyScale();
                Location = new Point(screenRect.Value.Left - 1, screenRect.Value.Top - 1);
            }
            else
            {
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
            }

            BuildMenu();
            if (_opacity < 0.999) Opacity = _opacity;

            OpenPins.Add(this);
            FormClosed += delegate { OpenPins.Remove(this); };
        }

        private void BuildMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = new Font("Microsoft YaHei", 9f);

            menu.Items.Add("识别文字…     Ctrl+Shift+O", null, delegate { ReadPin(); });
            menu.Items.Add("撤销文字标记   Ctrl+Z", null, delegate { UndoMark(); });
            menu.Items.Add(new ToolStripSeparator());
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

            ToolStripMenuItem zoom = new ToolStripMenuItem("缩放比例");
            foreach (double p in new double[] { 0.25, 0.5, 1.0, 1.5, 2.0 })
            {
                double preset = p;
                ToolStripMenuItem zi = new ToolStripMenuItem((int)Math.Round(preset * 100) + "%");
                zi.Click += delegate
                {
                    _scale = preset;
                    ApplyScale();
                };
                zoom.DropDownItems.Add(zi);
            }
            menu.Items.Add(zoom);

            ToolStripMenuItem rotate = new ToolStripMenuItem("旋转 / 镜像");
            ToolStripMenuItem r90 = new ToolStripMenuItem("顺时针旋转 90°");
            r90.Click += delegate { RotateBitmap(RotateFlipType.Rotate90FlipNone); };
            rotate.DropDownItems.Add(r90);
            ToolStripMenuItem mx = new ToolStripMenuItem("水平镜像");
            mx.Click += delegate { RotateBitmap(RotateFlipType.RotateNoneFlipX); };
            rotate.DropDownItems.Add(mx);
            ToolStripMenuItem my = new ToolStripMenuItem("垂直镜像");
            my.Click += delegate { RotateBitmap(RotateFlipType.RotateNoneFlipY); };
            rotate.DropDownItems.Add(my);
            menu.Items.Add(rotate);

            ToolStripMenuItem filter = new ToolStripMenuItem("滤镜");
            ToolStripMenuItem gray = new ToolStripMenuItem("灰度");
            gray.Click += delegate { ApplyMatrix(ColorMatrixForGray()); };
            filter.DropDownItems.Add(gray);
            ToolStripMenuItem invert = new ToolStripMenuItem("反色");
            invert.Click += delegate { ApplyMatrix(ColorMatrixForInvert()); };
            filter.DropDownItems.Add(invert);
            menu.Items.Add(filter);

            ToolStripMenuItem alwaysTop = new ToolStripMenuItem("总在最前");
            alwaysTop.CheckOnClick = true;
            alwaysTop.Checked = TopMost;
            alwaysTop.CheckedChanged += delegate { TopMost = alwaysTop.Checked; };
            menu.Items.Add(alwaysTop);

            ToolStripMenuItem mount = new ToolStripMenuItem("挂载到屏幕顶部");
            mount.Click += delegate
            {
                MountForm.ShowMounted(new Bitmap(_bmp), Screen.FromControl(this));
            };
            menu.Items.Add(mount);

            ToolStripMenuItem through = new ToolStripMenuItem(
                "鼠标穿透（" + AppSettings.Current.PassThroughHotkey + "）");
            through.CheckOnClick = true;
            through.Checked = _clickThrough;
            through.CheckedChanged += delegate
            {
                if (through.Checked != _clickThrough)
                    SetClickThrough(through.Checked);
            };
            _throughItem = through;
            menu.Items.Add(through);

            ToolStripMenuItem solo = new ToolStripMenuItem("隐藏其他贴图");
            solo.CheckOnClick = true;
            solo.CheckedChanged += delegate
            {
                foreach (PinForm p in OpenPins)
                    if (p != this) p.Visible = !solo.Checked;
            };
            menu.Items.Add(solo);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem close = new ToolStripMenuItem("关闭贴图");
            close.Click += delegate { Close(); };
            menu.Items.Add(close);

            ContextMenuStrip = menu;
        }

        /// <summary>切换鼠标所在贴图的穿透状态；没有贴图时返回提示文字。</summary>
        public static string ToggleClickThroughAtCursor()
        {
            Point cursor = NativeMethods.CursorPosition();
            PinForm target = null;
            for (int i = OpenPins.Count - 1; i >= 0; i--)
            {
                PinForm pin = OpenPins[i];
                if (!pin.IsDisposed && pin.Visible && pin.Bounds.Contains(cursor))
                {
                    target = pin;
                    break;
                }
            }

            if (target == null)
                return "请把鼠标移到要穿透的贴图上，再按鼠标穿透快捷键。";

            target.SetClickThrough(!target._clickThrough);
            return target._clickThrough
                ? "已开启鼠标穿透，点击会落到下层窗口；再按一次即可关闭。"
                : "已关闭鼠标穿透，贴图恢复可点击。";
        }

        public void SetClickThrough(bool enabled)
        {
            if (_clickThrough == enabled) return;
            _clickThrough = enabled;

            if (IsHandleCreated)
            {
                UpdateStyles();
                if (_clickThrough || _opacity < 0.999)
                {
                    byte alpha = (byte)Math.Max(1, Math.Min(255, (int)Math.Round(_opacity * 255)));
                    NativeMethods.SetLayeredWindowAttributes(Handle, 0, alpha, NativeMethods.LWA_ALPHA);
                }
            }

            if (_throughItem != null)
            {
                _throughItem.Checked = enabled;
                _throughItem.Text = enabled
                    ? "鼠标穿透：已开启（" + AppSettings.Current.PassThroughHotkey + "）"
                    : "鼠标穿透（" + AppSettings.Current.PassThroughHotkey + "）";
            }
            Invalidate();
        }

        private void RotateBitmap(RotateFlipType type)
        {
            try
            {
                ResetPinText();
                _bmp.RotateFlip(type);
                ApplyScale();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "贴图旋转失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ApplyMatrix(ColorMatrix matrix)
        {
            Bitmap next = null;
            try
            {
                next = new Bitmap(_bmp.Width, _bmp.Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(next))
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(matrix);
                    g.DrawImage(_bmp, new Rectangle(0, 0, next.Width, next.Height),
                        0, 0, _bmp.Width, _bmp.Height, GraphicsUnit.Pixel, ia);
                }
                ReplaceBitmap(next);
            }
            catch (Exception ex)
            {
                if (!ReferenceEquals(next, _bmp)) next?.Dispose();
                MessageBox.Show(this, ex.Message, "贴图处理失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ReplaceBitmap(Bitmap next)
        {
            ResetPinText();
            Bitmap old = _bmp;
            _bmp = next;
            if (old != null) old.Dispose();
            ApplyScale();
        }

        private static ColorMatrix ColorMatrixForGray()
        {
            return new ColorMatrix(new float[][]
            {
                new float[] { 0.299f, 0.299f, 0.299f, 0, 0 },
                new float[] { 0.587f, 0.587f, 0.587f, 0, 0 },
                new float[] { 0.114f, 0.114f, 0.114f, 0, 0 },
                new float[] { 0, 0, 0, 1, 0 },
                new float[] { 0, 0, 0, 0, 1 }
            });
        }

        private static ColorMatrix ColorMatrixForInvert()
        {
            return new ColorMatrix(new float[][]
            {
                new float[] { -1, 0, 0, 0, 0 },
                new float[] { 0, -1, 0, 0, 0 },
                new float[] { 0, 0, -1, 0, 0 },
                new float[] { 0, 0, 0, 1, 0 },
                new float[] { 1, 1, 1, 0, 1 }
            });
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

            PaintSelection(g);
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

            ClearSelection();
            int word = WordAt(e.Location);
            if (word >= 0 && (ModifierKeys & Keys.Control) == 0)
            {
                _startWord = _endWord = word;
                _selecting = true;
                Capture = true;
                Invalidate();
                return;
            }
            _dragging = true;
            _dragPoint = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (_selecting)
            {
                int next = WordAt(e.Location);
                if (next >= 0 && _endWord != next) { _endWord = next; Invalidate(); }
                return;
            }
            if (!_resizing && !_dragging && _scan == null)
                Cursor = WordAt(e.Location) >= 0 && (ModifierKeys & Keys.Control) == 0 ? Cursors.IBeam : Cursors.Default;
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
            if (_selecting && e.Button == MouseButtons.Left)
            {
                _selecting = false;
                Capture = false;
                ShowWordMenu(e.Location);
                return;
            }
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
            if (e.KeyCode == Keys.Escape) { if (First >= 0) ClearSelection(); else Close(); }
            else if (e.Control && e.Shift && e.KeyCode == Keys.O) ReadPin();
            else if (e.Control && e.KeyCode == Keys.Z) UndoMark();
            else if (e.Control && e.KeyCode == Keys.C && First >= 0) CopyWords();
            else if (e.Control && e.KeyCode == Keys.C) CopyImage();
        }

        private void CopyImage()
        {
            try
            {
                Clipboard.SetImage(_bmp);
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
                dlg.FileName = "SnapPin_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".png";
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
            if (disposing)
            {
                OpenPins.Remove(this);
                ResetPinText();
                _selectionMenu?.Dispose();
                ContextMenuStrip?.Dispose();
                _bmp?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
