using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>首次调用功能后创建，负责菜单和各功能窗口的调度。</summary>
    internal sealed class MainForm : Form
    {
        private readonly TrayHost _tray;
        private ContextMenuStrip _menu;
        private readonly List<ToolStripMenuItem> _hotkeyItems = new List<ToolStripMenuItem>();
        private bool _busy;
        private MagnifierForm _magnifier;
        private ColorPickerForm _colorPicker;
        private SettingsForm _settings;

        public MainForm(TrayHost tray, int first)
        {
            _tray = tray;
            Text = "SnapPin";
            ShowInTaskbar = false;
            WindowState = FormWindowState.Minimized;
            FormBorderStyle = FormBorderStyle.None;
            Opacity = 0;
            Size = new Size(1, 1);

            IntPtr forceHandle = Handle;
            _tray.Command += QueueCommand;
            QueueCommand(first);
        }

        private void QueueCommand(int id)
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            try { BeginInvoke((Action)(() => Dispatch(id))); }
            catch (InvalidOperationException) { } // 正在关闭
        }

        protected override void SetVisibleCore(bool value)
        {
            // 主窗永远不显示，只作为热键消息的宿主
            base.SetVisibleCore(false);
        }

        private void BuildMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = new Font("Microsoft YaHei", 9f);

            ToolStripMenuItem cap = new ToolStripMenuItem("区域截图");
            cap.Click += delegate { DoCapture(CaptureMode.Rect); };
            menu.Items.Add(cap);
            menu.Items.Add("录制屏幕…    MP4 / GIF", null, delegate { DoCapture(CaptureMode.Record); });
            _hotkeyItems.Add(cap);

            ToolStripMenuItem delay = new ToolStripMenuItem("延时截图");
            foreach (int sec in new int[] { 3, 5, 10 })
            {
                int s = sec;
                ToolStripMenuItem item = new ToolStripMenuItem(s + " 秒后截图");
                item.Click += delegate { DelayCapture(s); };
                delay.DropDownItems.Add(item);
            }
            menu.Items.Add(delay);

            ToolStripMenuItem repeat = new ToolStripMenuItem("重复上次截屏区域");
            repeat.Click += delegate { RepeatLastRegion(); };
            menu.Items.Add(repeat);

            ToolStripMenuItem scroll = new ToolStripMenuItem("滚动长截图");
            scroll.Click += delegate { DoCapture(CaptureMode.Scroll); };
            menu.Items.Add(scroll);
            _hotkeyItems.Add(scroll);

            ToolStripMenuItem pin = new ToolStripMenuItem("贴图（剪贴板图片）");
            pin.Click += delegate { DoPinClipboard(); };
            menu.Items.Add(pin);
            _hotkeyItems.Add(pin);

            ToolStripMenuItem through = new ToolStripMenuItem("切换贴图鼠标穿透");
            through.Click += delegate { TogglePinPassthrough(); };
            menu.Items.Add(through);
            _hotkeyItems.Add(through);

            ToolStripMenuItem color = new ToolStripMenuItem("取色器");
            color.Click += delegate { DoColorPicker(); };
            menu.Items.Add(color);
            _hotkeyItems.Add(color);

            ToolStripMenuItem ruler = new ToolStripMenuItem("屏幕标尺");
            ruler.Click += delegate { DoRuler(); };
            menu.Items.Add(ruler);
            _hotkeyItems.Add(ruler);

            ToolStripMenuItem magnifier = new ToolStripMenuItem("放大镜");
            magnifier.Click += delegate { DoMagnifier(); };
            menu.Items.Add(magnifier);
            _hotkeyItems.Add(magnifier);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem settings = new ToolStripMenuItem("设置…");
            settings.Click += delegate { ShowSettings(); };
            menu.Items.Add(settings);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exit = new ToolStripMenuItem("退出 SnapPin");
            exit.Click += delegate { ExitApp(); };
            menu.Items.Add(exit);

            _menu = menu;
            RefreshMenuText();
        }

        private void RefreshMenuText()
        {
            AppSettings cfg = AppSettings.Current;
            if (_hotkeyItems.Count == 7)
            {
                _hotkeyItems[0].Text = "区域截图    " + DisplayHotkey(cfg.CaptureHotkey);
                _hotkeyItems[1].Text = "滚动长截图    " + DisplayHotkey(cfg.ScrollHotkey);
                _hotkeyItems[2].Text = "贴图（剪贴板图片）    " + DisplayHotkey(cfg.PinHotkey);
                _hotkeyItems[3].Text = "切换贴图鼠标穿透    " + DisplayHotkey(cfg.PassThroughHotkey);
                _hotkeyItems[4].Text = "取色器    " + DisplayHotkey(cfg.ColorHotkey);
                _hotkeyItems[5].Text = "屏幕标尺    " + DisplayHotkey(cfg.RulerHotkey);
                _hotkeyItems[6].Text = "放大镜    " + DisplayHotkey(cfg.MagnifierHotkey);
            }
        }

        private static string DisplayHotkey(string text)
        {
            return string.IsNullOrEmpty(text) ? "未设置" : text;
        }

        private void Dispatch(int id)
        {
            switch (id)
            {
                case TrayHost.Menu:
                    if (_menu == null) BuildMenu();
                    NativeMethods.SetForegroundWindow(_tray.Handle);
                    _menu.Show(Cursor.Position);
                    break;
                case TrayHost.Capture: DoCapture(CaptureMode.Rect); break;
                case TrayHost.Pin: DoPinClipboard(); break;
                case TrayHost.Scroll: DoCapture(CaptureMode.Scroll); break;
                case TrayHost.Color: DoColorPicker(); break;
                case TrayHost.Ruler: DoRuler(); break;
                case TrayHost.Magnifier: DoMagnifier(); break;
                case TrayHost.PassThrough: TogglePinPassthrough(); break;
            }
        }

        // ───────── 功能 ─────────

        private void DoCapture(CaptureMode mode)
        {
            if (_busy) return;
            _busy = true;

            Bitmap screen = null;
            try
            {
                Rectangle bounds;
                screen = ScreenCapture.CaptureVirtualScreen(out bounds, AppSettings.Current.CaptureCursor);

                using (CaptureOverlay overlay = new CaptureOverlay(screen, bounds, mode))
                {
                    screen = null; // 交给 overlay 释放

                    overlay.ShowDialog();

                    if (!overlay.Confirmed) return;

                    if (mode == CaptureMode.Record)
                    {
                        RecordForm.Open(overlay.SelectedScreenRect);
                        return;
                    }
                    if (mode == CaptureMode.Rect)
                    {
                        string message = overlay.ResultMessage;
                        AppSettings cfg = AppSettings.Current;
                        Rectangle r = overlay.SelectedScreenRect;
                        if (r.Width > 1 && r.Height > 1)
                        {
                            cfg.LastRect = r.X + "," + r.Y + "," + r.Width + "," + r.Height;
                            if (!cfg.Save())
                                message += " 上次选区仅在本次运行期间有效。";
                        }

                        if (!string.IsNullOrEmpty(message)) Toast(message);
                    }
                    else
                    {
                        ScrollCaptureBar bar = new ScrollCaptureBar(overlay.SelectedScreenRect);
                        bar.Show();
                    }
                }
            }
            catch (Exception ex)
            {
                Toast("截图失败：" + ex.Message);
            }
            finally
            {
                if (screen != null) screen.Dispose();
                _busy = false;
            }
        }

        private void DelayCapture(int seconds)
        {
            Toast(seconds + " 秒后开始截图，先把目标窗口准备好。");
            Timer t = new Timer();
            t.Interval = seconds * 1000;
            t.Tick += delegate
            {
                t.Stop();
                t.Dispose();
                try { DoCapture(CaptureMode.Rect); } catch { }
            };
            t.Start();
        }

        private void RepeatLastRegion()
        {
            if (_busy) return;

            AppSettings cfg = AppSettings.Current;
            string[] parts = (cfg.LastRect ?? "").Split(',');
            if (parts.Length != 4)
            {
                Toast("还没有保存过截屏区域，先按 " + cfg.CaptureHotkey + " 截一次。");
                return;
            }

            int x, y, w, h;
            if (!int.TryParse(parts[0], out x) || !int.TryParse(parts[1], out y) ||
                !int.TryParse(parts[2], out w) || !int.TryParse(parts[3], out h) || w < 2 || h < 2)
            {
                Toast("上次的截屏区域记录无效，请重新截取。");
                return;
            }

            _busy = true;
            Bitmap shot = null;
            try
            {
                Rectangle virtualBounds = ScreenCapture.VirtualBounds();
                Rectangle rect = new Rectangle(x, y, w, h);
                rect.Intersect(virtualBounds);
                if (rect.Width < 2 || rect.Height < 2)
                {
                    Toast("上次的截屏区域已经不在屏幕范围内了。");
                    return;
                }

                Rectangle bounds;
                shot = ScreenCapture.CaptureVirtualScreen(out bounds, cfg.CaptureCursor);
                Rectangle screenRect = rect;
                using (CaptureOverlay overlay = new CaptureOverlay(shot, bounds, CaptureMode.Rect, screenRect))
                {
                    shot = null;
                    overlay.ShowDialog();
                    if (overlay.Confirmed && !string.IsNullOrEmpty(overlay.ResultMessage))
                        Toast(overlay.ResultMessage);
                }
            }
            catch (Exception ex)
            {
                Toast("按上次区域截图失败：" + ex.Message);
            }
            finally
            {
                shot?.Dispose();
                _busy = false;
            }
        }

        private void DoPinClipboard()
        {
            try
            {
                if (!Clipboard.ContainsImage())
                {
                    Toast("剪贴板里没有图片。先截图或复制一张图，再按 " + AppSettings.Current.PinHotkey + "。");
                    return;
                }

                Image img = Clipboard.GetImage();
                if (img == null)
                {
                    Toast("读取剪贴板图片失败。");
                    return;
                }
                Bitmap copy = null;
                PinForm pin = null;
                try
                {
                    copy = img as Bitmap ?? new Bitmap(img);
                    if (ReferenceEquals(copy, img)) img = null;
                    pin = new PinForm(copy);
                    copy = null;
                    pin.Show();
                    pin = null;
                }
                finally
                {
                    img?.Dispose();
                    copy?.Dispose();
                    pin?.Dispose();
                }
            }
            catch (Exception ex)
            {
                Toast("贴图失败：" + ex.Message);
            }
        }

        private void DoColorPicker()
        {
            try
            {
                if (CaptureOverlay.Active != null && !CaptureOverlay.Active.IsDisposed)
                {
                    CaptureOverlay.Active.ToggleColorPicker();
                    return;
                }

                if (_colorPicker != null && !_colorPicker.IsDisposed)
                {
                    _colorPicker.Close();
                    return;
                }

                Rectangle bounds;
                Bitmap screen = ScreenCapture.CaptureVirtualScreen(out bounds);
                _colorPicker = new ColorPickerForm(screen, bounds);
                _colorPicker.FormClosed += delegate { _colorPicker = null; };
                _colorPicker.Show();
            }
            catch (Exception ex)
            {
                Toast("取色器打开失败：" + ex.Message);
            }
        }

        private void DoRuler()
        {
            try
            {
                Rectangle bounds;
                Bitmap screen = ScreenCapture.CaptureVirtualScreen(out bounds);
                using (RulerForm ruler = new RulerForm(screen, bounds))
                {
                    ruler.ShowDialog();
                }
            }
            catch (Exception ex)
            {
                Toast("标尺打开失败：" + ex.Message);
            }
        }

        private void DoMagnifier()
        {
            try
            {
                if (_magnifier != null && !_magnifier.IsDisposed)
                {
                    _magnifier.Activate();
                    return;
                }

                _magnifier = new MagnifierForm();
                _magnifier.FormClosed += delegate { _magnifier = null; };
                _magnifier.Show();
            }
            catch (Exception ex)
            {
                Toast("放大镜打开失败：" + ex.Message);
            }
        }

        private void ShowSettings()
        {
            if (_settings != null) { _settings.Activate(); return; }
            using (SettingsForm f = new SettingsForm())
            {
                _settings = f;
                _tray.RecordKey += f.TryRecordHotkey;
                DialogResult result;
                try { result = f.ShowDialog(); }
                finally
                {
                    _tray.RecordKey -= f.TryRecordHotkey;
                    _settings = null;
                }
                if (result == DialogResult.OK)
                {
                    bool success = _tray.RegisterAll();
                    RefreshMenuText();
                    MountForm.ApplySettings();
                    if (success) Toast("设置已保存，热键已重新注册。");
                }
            }
        }

        private void TogglePinPassthrough()
        {
            string message = MountForm.ToggleClickThroughAtCursor();
            if (message == null) message = PinForm.ToggleClickThroughAtCursor();
            Toast(message);
        }

        private void Toast(string message) => _tray.Toast(message);

        private static void ExitApp() => Application.Exit();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tray.Command -= QueueCommand;
                _menu?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
