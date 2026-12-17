using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>
    /// 顶部挂载浮窗：贴在屏幕工作区顶部，平时只露出一条窄边，鼠标移入展开缩略图。
    /// 支持滚轮缩放、Ctrl+滚轮调透明度、鼠标穿透，以及把缩略图拖出为临时 PNG 文件。
    /// </summary>
    internal sealed class MountForm : Form
    {
        private const int CollapsedHeight = 7;
        private const int MinPreviewWidth = 140;
        private const int MaxPreviewWidth = 520;
        private const int MountGap = 12;
        private const int RowStep = 9;
        private static readonly Color Accent = Color.FromArgb(30, 136, 229);
        private static readonly Color BarBack = Color.FromArgb(247, 248, 250);
        private static readonly List<MountForm> OpenMounts = new List<MountForm>();

        private readonly Bitmap _bmp;
        private readonly Screen _screen;
        private readonly Timer _collapseTimer;
        private readonly Timer _expandTimer;
        private readonly Timer _hoverTimer;
        private ToolStripMenuItem _opacityItem;
        private ToolStripMenuItem _throughItem;

        private int _layoutX = int.MinValue;
        private int _layoutRow;
        private int _previewWidth = 240;
        private double _opacity = 1.0;
        private bool _clickThrough;
        private bool _expanded;
        private bool _menuOpen;
        private bool _dragArmed;
        private bool _draggingOut;
        private Point _dragStart;
        private string _dragTempFile;
        private MemoryStream _preferredDropEffect;
        private Bitmap _dragBitmap;

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_TOOLWINDOW;
                if (_clickThrough || _opacity < 0.999)
                    cp.ExStyle |= NativeMethods.WS_EX_LAYERED;
                if (_clickThrough)
                    cp.ExStyle |= NativeMethods.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        public MountForm(Bitmap image, Screen screen)
        {
            _bmp = image;
            _screen = screen ?? Screen.PrimaryScreen;

            FormBorderStyle = FormBorderStyle.None;
            TopMost = AppSettings.Current.MountTopMost;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            KeyPreview = false;
            BackColor = BarBack;
            Text = "SnapPin 顶部挂载";

            AppSettings cfg = AppSettings.Current;
            _opacity = Math.Max(0.2, Math.Min(1.0, cfg.PinOpacity / 100.0));
            _previewWidth = InitialPreviewWidth();

            _collapseTimer = new Timer();
            _collapseTimer.Interval = cfg.MountCollapseDelay;
            _collapseTimer.Tick += delegate
            {
                if (!_draggingOut && !_menuOpen && !Bounds.Contains(Cursor.Position))
                    Collapse();
            };

            _expandTimer = new Timer();
            _expandTimer.Interval = Math.Max(1, cfg.MountExpandDelay);
            _expandTimer.Tick += delegate
            {
                _expandTimer.Stop();
                if (Bounds.Contains(Cursor.Position)) Expand();
            };

            // 穿透状态下窗体收不到鼠标消息，用轻量轮询模拟悬停：能展开预览，但点击仍穿透到下层。
            _hoverTimer = new Timer();
            _hoverTimer.Interval = 80;
            _hoverTimer.Tick += delegate
            {
                if (!_clickThrough || !Visible) return;
                if (Bounds.Contains(Cursor.Position))
                {
                    _collapseTimer.Stop();
                    if (!_expanded) Expand();
                }
                else if (_expanded && !_menuOpen && !_collapseTimer.Enabled)
                {
                    StartCollapse();
                }
            };

            ClientSize = new Size(_previewWidth, CollapsedHeight);
            BuildMenu();
            if (_opacity < 0.999) Opacity = _opacity;

            OpenMounts.Add(this);
            RelayoutMounts(_screen);
            FormClosed += delegate
            {
                OpenMounts.Remove(this);
                RelayoutMounts(_screen);
                if (_preferredDropEffect != null) _preferredDropEffect.Dispose();
                if (_dragBitmap != null) _dragBitmap.Dispose();
            };

            UpdateRegion();
            CleanupOldMountFiles();
        }

        internal static void ShowMounted(Bitmap image, Screen screen)
        {
            if (image == null) return;
            MountForm form = new MountForm(image, screen);
            form.Show();
            form.ResetCollapsed();
        }

        internal void ResetCollapsed()
        {
            Collapse();
        }

        /// <summary>切换鼠标所在挂载浮窗的穿透状态；没有挂载浮窗时返回 null。</summary>
        internal static string ToggleClickThroughAtCursor()
        {
            Point cursor = NativeMethods.CursorPosition();
            for (int i = OpenMounts.Count - 1; i >= 0; i--)
            {
                MountForm mount = OpenMounts[i];
                if (!mount.IsDisposed && mount.Visible && mount.Bounds.Contains(cursor))
                {
                    mount.SetClickThrough(!mount._clickThrough);
                    return mount._clickThrough
                        ? "挂载浮窗已开启鼠标穿透，再按一次即可关闭。"
                        : "挂载浮窗已关闭鼠标穿透。";
                }
            }
            return null;
        }

        private int InitialPreviewWidth()
        {
            int available = Math.Max(200, _screen.WorkingArea.Width - 16);
            int width = Math.Max(MinPreviewWidth, Math.Min(MaxPreviewWidth, AppSettings.Current.MountWidth));
            return Math.Max(MinPreviewWidth, Math.Min(Math.Min(MaxPreviewWidth, available), width));
        }

        private int ExpandedHeight()
        {
            int width = Math.Max(1, _previewWidth - 2);
            double ratio = (double)_bmp.Height / Math.Max(1, _bmp.Width);
            int height = (int)Math.Round(width * ratio);
            int max = Math.Max(120, Math.Min(600, AppSettings.Current.MountMaxHeight));
            return Math.Max(72, Math.Min(max, height)) + 2;
        }

        private void PositionAtTop()
        {
            Rectangle wa = _screen.WorkingArea;
            int x = _layoutX == int.MinValue ? wa.Left + (wa.Width - Width) / 2 : _layoutX;
            Location = new Point(x, wa.Top + _layoutRow * RowStep);
        }

        /// <summary>
        /// 把同一块屏幕上的挂载按挂载顺序在顶端居中平铺；一行放不下时自动换到下一行。
        /// 关闭“自动平铺”或只有一个挂载时，仍保持居中叠放。
        /// </summary>
        internal static void RelayoutMounts(Screen screen)
        {
            if (screen == null) return;

            List<MountForm> list = new List<MountForm>();
            for (int i = 0; i < OpenMounts.Count; i++)
            {
                MountForm m = OpenMounts[i];
                if (m.IsDisposed) continue;
                if (m._screen.DeviceName == screen.DeviceName) list.Add(m);
            }
            if (list.Count == 0) return;

            Rectangle wa = screen.WorkingArea;
            int margin = 8;
            int available = Math.Max(200, wa.Width - margin * 2);

            if (list.Count == 1 || !AppSettings.Current.MountAutoTile)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    MountForm m = list[i];
                    m._layoutRow = 0;
                    m._layoutX = wa.Left + (wa.Width - m.Width) / 2;
                    m.PositionAtTop();
                }
                return;
            }

            List<List<MountForm>> rows = new List<List<MountForm>>();
            List<MountForm> row = new List<MountForm>();
            int rowWidth = 0;
            for (int i = 0; i < list.Count; i++)
            {
                MountForm m = list[i];
                int extra = m.Width + (row.Count > 0 ? MountGap : 0);
                if (row.Count > 0 && rowWidth + extra > available)
                {
                    rows.Add(row);
                    row = new List<MountForm>();
                    rowWidth = 0;
                    extra = m.Width;
                }
                row.Add(m);
                rowWidth += extra;
            }
            if (row.Count > 0) rows.Add(row);

            for (int r = 0; r < rows.Count; r++)
            {
                int total = -MountGap;
                for (int i = 0; i < rows[r].Count; i++) total += rows[r][i].Width + MountGap;

                int x = wa.Left + Math.Max(margin, (wa.Width - total) / 2);
                for (int i = 0; i < rows[r].Count; i++)
                {
                    MountForm m = rows[r][i];
                    m._layoutRow = r;
                    m._layoutX = x;
                    m.PositionAtTop();
                    x += m.Width + MountGap;
                }
            }
        }

        /// <summary>设置保存后让已经打开的挂载立即套用新的延迟、总在最前和平铺方式。</summary>
        internal static void ApplySettings()
        {
            AppSettings cfg = AppSettings.Current;
            for (int i = 0; i < OpenMounts.Count; i++)
            {
                MountForm m = OpenMounts[i];
                if (m.IsDisposed) continue;
                m._collapseTimer.Interval = cfg.MountCollapseDelay;
                m._expandTimer.Interval = Math.Max(1, cfg.MountExpandDelay);
                m.TopMost = cfg.MountTopMost;
                if (m._expanded)
                {
                    m.ClientSize = new Size(m._previewWidth, m.ExpandedHeight());
                    m.UpdateRegion();
                    m.Invalidate();
                }
            }

            List<string> screens = new List<string>();
            for (int i = 0; i < OpenMounts.Count; i++)
            {
                string name = OpenMounts[i]._screen.DeviceName;
                if (!screens.Contains(name)) screens.Add(name);
            }
            for (int i = 0; i < screens.Count; i++)
            {
                for (int j = 0; j < Screen.AllScreens.Length; j++)
                {
                    if (Screen.AllScreens[j].DeviceName == screens[i])
                    {
                        RelayoutMounts(Screen.AllScreens[j]);
                        break;
                    }
                }
            }
        }

        private void Expand()
        {
            _collapseTimer.Stop();
            _expanded = true;
            ClientSize = new Size(_previewWidth, ExpandedHeight());
            PositionAtTop();
            UpdateRegion();
            Invalidate();
        }

        private void Collapse()
        {
            _expandTimer.Stop();
            _collapseTimer.Stop();
            _expanded = false;
            ClientSize = new Size(_previewWidth, CollapsedHeight);
            PositionAtTop();
            UpdateRegion();
            Invalidate();
        }

        private void StartCollapse()
        {
            _expandTimer.Stop();
            if (!_expanded || _draggingOut || _menuOpen) return;
            _collapseTimer.Stop();
            _collapseTimer.Start();
        }

        private void ApplyPreviewWidth(int width)
        {
            _previewWidth = Math.Max(MinPreviewWidth,
                Math.Min(Math.Min(MaxPreviewWidth, _screen.WorkingArea.Width - 16), width));
            if (_expanded)
            {
                ClientSize = new Size(_previewWidth, ExpandedHeight());
                UpdateRegion();
                Invalidate();
            }
            RelayoutMounts(_screen);
        }

        private void UpdateRegion()
        {
            if (Width <= 0 || Height <= 0)
            {
                Region = null;
                return;
            }
            using (GraphicsPath path = RoundedBottomPath(new RectangleF(0, 0, Width, Height), 8f))
                Region = new Region(path);
        }

        private static GraphicsPath RoundedBottomPath(RectangleF r, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Min(Math.Max(1f, radius * 2f), Math.Min(r.Width, r.Height));
            path.StartFigure();
            path.AddLine(r.X, r.Y, r.Right, r.Y);
            path.AddLine(r.Right, r.Y, r.Right, r.Bottom - d);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddLine(r.Right - d, r.Bottom, r.X + d, r.Bottom);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.AddLine(r.X, r.Bottom - d, r.X, r.Y);
            path.CloseFigure();
            return path;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(BarBack);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            Rectangle bounds = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
            if (!_expanded || ClientSize.Height <= CollapsedHeight + 2)
            {
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(250, 251, 253)))
                    g.FillRectangle(fill, bounds);
                using (Pen edge = new Pen(Accent, 1.4f))
                    g.DrawLine(edge, 1, Height - 1, Width - 2, Height - 1);
                int cx = Width / 2;
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(120, 132, 145)))
                {
                    g.FillEllipse(dot, cx - 11, Height / 2 - 1, 4, 3);
                    g.FillEllipse(dot, cx - 2, Height / 2 - 1, 4, 3);
                    g.FillEllipse(dot, cx + 7, Height / 2 - 1, 4, 3);
                }
                return;
            }

            Rectangle dest = FitRect(bounds, _bmp.Size);
            g.DrawImage(_bmp, dest);

            // 顶部一条很窄的半透明抓取带，提示这里可以按住拖出文件。
            using (SolidBrush grip = new SolidBrush(Color.FromArgb(52, 20, 26, 34)))
                g.FillRectangle(grip, 0, 0, Width, 8);
            using (SolidBrush dots = new SolidBrush(Color.FromArgb(190, 255, 255, 255)))
            {
                int cx = Width / 2;
                g.FillEllipse(dots, cx - 12, 3, 3, 3);
                g.FillEllipse(dots, cx - 2, 3, 3, 3);
                g.FillEllipse(dots, cx + 8, 3, 3, 3);
            }

            using (Pen border = new Pen(Accent, 1f))
                g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        }

        private static Rectangle FitRect(Rectangle container, Size image)
        {
            if (image.Width <= 0 || image.Height <= 0) return container;
            double scale = Math.Min((double)container.Width / image.Width,
                (double)container.Height / image.Height);
            int w = Math.Max(1, (int)Math.Round(image.Width * scale));
            int h = Math.Max(1, (int)Math.Round(image.Height * scale));
            return new Rectangle(container.X + (container.Width - w) / 2,
                container.Y + (container.Height - h) / 2, w, h);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            // 穿透状态下鼠标不应该能唤醒挂载，哪怕系统仍把悬停消息送了进来。
            if (_clickThrough) return;

            BringToFront();
            _collapseTimer.Stop();
            _expandTimer.Stop();
            if (AppSettings.Current.MountExpandDelay <= 30) Expand();
            else _expandTimer.Start();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _expandTimer.Stop();
            if (_clickThrough) return;
            StartCollapse();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (_clickThrough) return;
            if (e.Button != MouseButtons.Left) return;
            _expandTimer.Stop();
            _collapseTimer.Stop();
            _dragArmed = true;
            _draggingOut = false;
            _dragStart = e.Location;
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_clickThrough || !_dragArmed || e.Button != MouseButtons.Left) return;
            int dx = Math.Abs(e.X - _dragStart.X);
            int dy = Math.Abs(e.Y - _dragStart.Y);
            if (dx < 7 && dy < 7) return;

            _dragArmed = false;
            _draggingOut = true;
            try
            {
                StartDragOut();
            }
            finally
            {
                _draggingOut = false;
                Capture = false;
            }
            if (!Bounds.Contains(Cursor.Position)) StartCollapse();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragArmed = false;
            Capture = false;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_clickThrough) return;
            if (ModifierKeys == Keys.Control)
            {
                _opacity += e.Delta > 0 ? 0.06 : -0.06;
                _opacity = Math.Max(0.2, Math.Min(1.0, _opacity));
                Opacity = _opacity;
                if (_opacityItem != null)
                    _opacityItem.Text = "不透明度 " + (int)Math.Round(_opacity * 100) + "%";
                return;
            }

            int step = e.Delta > 0 ? 20 : -20;
            ApplyPreviewWidth(_previewWidth + step);
        }

        private void StartDragOut()
        {
            try
            {
                _collapseTimer.Stop();
                string dir = Path.Combine(Path.GetTempPath(), "SnapPin", "Mount");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "SnapPin_Mount_" +
                    DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", System.Globalization.CultureInfo.InvariantCulture) + ".png");
                _bmp.Save(file, ImageFormat.Png);
                _dragTempFile = file;

                DataObject data = new DataObject();
                data.SetData(DataFormats.FileDrop, new string[] { file });
                _dragBitmap = new Bitmap(_bmp);
                data.SetData(DataFormats.Bitmap, true, _dragBitmap);

                // 让资源管理器按“移动”处理，浏览器/聊天窗口不支持时仍按普通文件拖放处理。
                if (_preferredDropEffect != null) _preferredDropEffect.Dispose();
                _preferredDropEffect = new MemoryStream(4);
                _preferredDropEffect.Write(BitConverter.GetBytes(2), 0, 4);
                _preferredDropEffect.Position = 0;
                data.SetData("Preferred DropEffect", _preferredDropEffect);

                DragDropEffects effect = DoDragDrop(data,
                    DragDropEffects.Copy | DragDropEffects.Move);

                if (effect == DragDropEffects.None && _dragTempFile == file)
                    TryDelete(file);
            }
            catch (Exception ex)
            {
                MessageBox.Show("拖出失败：" + ex.Message, "SnapPin",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                if (_dragBitmap != null)
                {
                    _dragBitmap.Dispose();
                    _dragBitmap = null;
                }
                if (_preferredDropEffect != null)
                {
                    _preferredDropEffect.Dispose();
                    _preferredDropEffect = null;
                }
            }
        }

        private static void TryDelete(string file)
        {
            try { if (File.Exists(file)) File.Delete(file); } catch { }
        }

        private static void CleanupOldMountFiles()
        {
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "SnapPin", "Mount");
                if (!Directory.Exists(dir)) return;
                DateTime cutoff = DateTime.Now.AddHours(-24);
                foreach (string file in Directory.GetFiles(dir, "SnapPin_Mount_*.png"))
                {
                    try
                    {
                        if (File.GetLastWriteTime(file) < cutoff) File.Delete(file);
                    }
                    catch { }
                }
            }
            catch { }
        }

        private void BuildMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = new Font("Microsoft YaHei", 9f);
            menu.Opening += delegate
            {
                _menuOpen = true;
                _collapseTimer.Stop();
            };
            menu.Closed += delegate
            {
                _menuOpen = false;
                if (!Bounds.Contains(Cursor.Position)) StartCollapse();
            };

            ToolStripMenuItem copy = new ToolStripMenuItem("复制到剪贴板");
            copy.Click += delegate { CopyImage(); };
            menu.Items.Add(copy);

            ToolStripMenuItem save = new ToolStripMenuItem("另存为…");
            save.Click += delegate { SaveImage(); };
            menu.Items.Add(save);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem reset = new ToolStripMenuItem("恢复默认大小");
            reset.Click += delegate { ApplyPreviewWidth(240); };
            menu.Items.Add(reset);

            ToolStripMenuItem zoom = new ToolStripMenuItem("缩略图宽度");
            foreach (int width in new int[] { 160, 200, 240, 320, 400 })
            {
                int preset = width;
                ToolStripMenuItem item = new ToolStripMenuItem(width + " px");
                item.Click += delegate { ApplyPreviewWidth(preset); };
                zoom.DropDownItems.Add(item);
            }
            menu.Items.Add(zoom);

            _opacityItem = new ToolStripMenuItem("不透明度 " +
                (int)Math.Round(_opacity * 100) + "%");
            _opacityItem.Click += delegate
            {
                _opacity = _opacity >= 0.99 ? 0.75 : 1.0;
                Opacity = _opacity;
                _opacityItem.Text = "不透明度 " + (int)Math.Round(_opacity * 100) + "%";
            };
            menu.Items.Add(_opacityItem);

            _throughItem = new ToolStripMenuItem(
                "鼠标穿透（" + AppSettings.Current.PassThroughHotkey + "）");
            _throughItem.CheckOnClick = true;
            _throughItem.Checked = _clickThrough;
            _throughItem.CheckedChanged += delegate
            {
                if (_throughItem.Checked != _clickThrough) SetClickThrough(_throughItem.Checked);
            };
            menu.Items.Add(_throughItem);

            ToolStripMenuItem alwaysTop = new ToolStripMenuItem("总在最前");
            alwaysTop.CheckOnClick = true;
            alwaysTop.Checked = AppSettings.Current.MountTopMost;
            alwaysTop.CheckedChanged += delegate { TopMost = alwaysTop.Checked; };
            menu.Items.Add(alwaysTop);

            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem close = new ToolStripMenuItem("取消挂载");
            close.Click += delegate { Close(); };
            menu.Items.Add(close);

            ContextMenuStrip = menu;
        }

        private void SetClickThrough(bool enabled)
        {
            if (_clickThrough == enabled) return;
            _clickThrough = enabled;

            // 穿透时点击落到下层，但仍允许悬停展开预览：改用轮询判断光标，不接收鼠标点击。
            if (enabled)
            {
                _expandTimer.Stop();
                _dragArmed = false;
                _draggingOut = false;
                Capture = false;
                _hoverTimer.Start();
                if (Bounds.Contains(Cursor.Position)) Expand();
            }
            else
            {
                _hoverTimer.Stop();
                if (!Bounds.Contains(Cursor.Position)) StartCollapse();
            }

            if (IsHandleCreated)
            {
                UpdateStyles();
                byte alpha = (byte)Math.Max(1, Math.Min(255,
                    (int)Math.Round(_opacity * 255)));
                NativeMethods.SetLayeredWindowAttributes(Handle, 0, alpha,
                    NativeMethods.LWA_ALPHA);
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

        private void CopyImage()
        {
            try
            {
                Clipboard.SetImage(_bmp);
            }
            catch (Exception ex)
            {
                MessageBox.Show("复制失败：" + ex.Message, "SnapPin",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
                    MessageBox.Show("保存失败：" + ex.Message, "SnapPin",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (_hoverTimer == null) return;
            if (Visible && _clickThrough) _hoverTimer.Start();
            else if (!Visible) _hoverTimer.Stop();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateRegion();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                OpenMounts.Remove(this);
                ContextMenuStrip?.Dispose();
                _collapseTimer.Dispose();
                _expandTimer.Dispose();
                _hoverTimer.Dispose();
                _bmp.Dispose();
                if (_preferredDropEffect != null) _preferredDropEffect.Dispose();
                if (_dragBitmap != null) _dragBitmap.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
