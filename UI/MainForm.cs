using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>常驻托盘的主控窗（自身不可见），负责注册全局热键和调度各功能窗。</summary>
    internal sealed class MainForm : Form
    {
        private const int IdCapture = 1;
        private const int IdPin = 2;
        private const int IdScroll = 3;
        private const int IdColor = 4;
        private const int IdRuler = 5;
        private const int IdMagnifier = 6;
        private const int IdPassThrough = 7;

        private readonly NotifyIcon _tray = new NotifyIcon();
        private readonly List<ToolStripMenuItem> _hotkeyItems = new List<ToolStripMenuItem>();
        private bool _busy;
        private bool _registered;
        private MagnifierForm _magnifier;
        private ColorPickerForm _colorPicker;

        public MainForm()
        {
            Text = "SnapPin";
            ShowInTaskbar = false;
            WindowState = FormWindowState.Minimized;
            FormBorderStyle = FormBorderStyle.None;
            Opacity = 0;
            Size = new Size(1, 1);

            BuildTray();

            IntPtr forceHandle = Handle;
            RegisterAll();

            AppSettings.Current.ApplyAutoStart();
        }

        protected override void SetVisibleCore(bool value)
        {
            // 主窗永远不显示，只作为热键消息的宿主
            base.SetVisibleCore(false);
        }

        private void BuildTray()
        {
            Icon icon;
            try
            {
                icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                icon = SystemIcons.Application;
            }

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = new Font("Microsoft YaHei", 9f);

            ToolStripMenuItem cap = new ToolStripMenuItem("区域截图");
            cap.Click += delegate { DoCapture(CaptureMode.Rect); };
            menu.Items.Add(cap);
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

            _tray.Icon = icon;
            _tray.Text = "SnapPin 截图贴图";
            _tray.ContextMenuStrip = menu;
            _tray.Visible = true;
            _tray.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                // 左键单击托盘图标直接进入区域截图；右键继续弹出菜单。
                if (e.Button == MouseButtons.Left) DoCapture(CaptureMode.Rect);
            };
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

        private void RegisterAll()
        {
            if (_registered)
            {
                NativeMethods.UnregisterHotKey(Handle, IdCapture);
                NativeMethods.UnregisterHotKey(Handle, IdPin);
                NativeMethods.UnregisterHotKey(Handle, IdScroll);
                NativeMethods.UnregisterHotKey(Handle, IdColor);
                NativeMethods.UnregisterHotKey(Handle, IdRuler);
                NativeMethods.UnregisterHotKey(Handle, IdMagnifier);
                NativeMethods.UnregisterHotKey(Handle, IdPassThrough);
                _registered = false;
            }

            AppSettings cfg = AppSettings.Current;
            List<string> failed = new List<string>();

            HotkeyDef cap = HotkeyDef.Parse(cfg.CaptureHotkey);
            HotkeyDef pin = HotkeyDef.Parse(cfg.PinHotkey);
            HotkeyDef scroll = HotkeyDef.Parse(cfg.ScrollHotkey);
            HotkeyDef color = HotkeyDef.Parse(cfg.ColorHotkey);
            HotkeyDef ruler = HotkeyDef.Parse(cfg.RulerHotkey);
            HotkeyDef magnifier = HotkeyDef.Parse(cfg.MagnifierHotkey);
            HotkeyDef passThrough = HotkeyDef.Parse(cfg.PassThroughHotkey);

            if (cap.Key != Keys.None && !cap.Register(Handle, IdCapture)) failed.Add("区域截图 " + cfg.CaptureHotkey);
            if (pin.Key != Keys.None && !pin.Register(Handle, IdPin)) failed.Add("贴图 " + cfg.PinHotkey);
            if (scroll.Key != Keys.None && !scroll.Register(Handle, IdScroll)) failed.Add("长截图 " + cfg.ScrollHotkey);
            if (color.Key != Keys.None && !color.Register(Handle, IdColor)) failed.Add("取色 " + cfg.ColorHotkey);
            if (ruler.Key != Keys.None && !ruler.Register(Handle, IdRuler)) failed.Add("屏幕标尺 " + cfg.RulerHotkey);
            if (magnifier.Key != Keys.None && !magnifier.Register(Handle, IdMagnifier)) failed.Add("放大镜 " + cfg.MagnifierHotkey);
            if (passThrough.Key != Keys.None && !passThrough.Register(Handle, IdPassThrough)) failed.Add("鼠标穿透 " + cfg.PassThroughHotkey);

            _registered = true;
            RefreshMenuText();

            if (failed.Count > 0)
            {
                Toast("这些热键被别的程序占用了：" + string.Join("、", failed.ToArray()) +
                      "。可在「设置」里换一组。");
            }
        }

        private void Dispatch(int id)
        {
            switch (id)
            {
                case IdCapture: DoCapture(CaptureMode.Rect); break;
                case IdPin: DoPinClipboard(); break;
                case IdScroll: DoCapture(CaptureMode.Scroll); break;
                case IdColor: DoColorPicker(); break;
                case IdRuler: DoRuler(); break;
                case IdMagnifier: DoMagnifier(); break;
                case IdPassThrough: TogglePinPassthrough(); break;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                try
                {
                    BeginInvoke((Action)delegate { Dispatch(id); });
                }
                catch
                {
                    // 窗柄已释放
                }
                return;
            }
            base.WndProc(ref m);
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

                    if (mode == CaptureMode.Rect)
                    {
                        AppSettings cfg = AppSettings.Current;
                        Rectangle r = overlay.SelectedScreenRect;
                        if (r.Width > 1 && r.Height > 1)
                        {
                            cfg.LastRect = r.X + "," + r.Y + "," + r.Width + "," + r.Height;
                            cfg.Save();
                        }

                        if (!string.IsNullOrEmpty(overlay.ResultMessage))
                            Toast(overlay.ResultMessage);
                    }
                    else
                    {
                        if (overlay.SelectedBitmap != null) overlay.SelectedBitmap.Dispose();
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
                Bitmap shot = ScreenCapture.CaptureVirtualScreen(out bounds, cfg.CaptureCursor);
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

                Bitmap copy = new Bitmap(img.Width, img.Height);
                using (Graphics g = Graphics.FromImage(copy))
                    g.DrawImage(img, 0, 0, img.Width, img.Height);
                img.Dispose();

                PinForm pin = new PinForm(copy);
                pin.Show();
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
            using (SettingsForm f = new SettingsForm())
            {
                if (f.ShowDialog() == DialogResult.OK)
                {
                    RegisterAll();
                    MountForm.ApplySettings();
                    Toast("设置已保存，热键已重新注册。");
                }
            }
        }

        private void TogglePinPassthrough()
        {
            string message = MountForm.ToggleClickThroughAtCursor();
            if (message == null) message = PinForm.ToggleClickThroughAtCursor();
            Toast(message);
        }

        private void Toast(string message)
        {
            try
            {
                _tray.ShowBalloonTip(2500, "SnapPin", message, ToolTipIcon.Info);
            }
            catch
            {
                // 气泡提示失败不影响功能
            }
        }

        private void ExitApp()
        {
            try
            {
                NativeMethods.UnregisterHotKey(Handle, IdCapture);
                NativeMethods.UnregisterHotKey(Handle, IdPin);
                NativeMethods.UnregisterHotKey(Handle, IdScroll);
                NativeMethods.UnregisterHotKey(Handle, IdColor);
                NativeMethods.UnregisterHotKey(Handle, IdRuler);
                NativeMethods.UnregisterHotKey(Handle, IdMagnifier);
                NativeMethods.UnregisterHotKey(Handle, IdPassThrough);
            }
            catch
            {
            }

            _tray.Visible = false;
            _tray.Dispose();
            Application.Exit();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_tray != null)
                {
                    _tray.Visible = false;
                    _tray.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }
}
