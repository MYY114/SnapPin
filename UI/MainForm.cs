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

        private readonly NotifyIcon _tray = new NotifyIcon();
        private readonly List<ToolStripMenuItem> _hotkeyItems = new List<ToolStripMenuItem>();
        private bool _busy;
        private bool _registered;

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

            ToolStripMenuItem scroll = new ToolStripMenuItem("滚动长截图");
            scroll.Click += delegate { DoCapture(CaptureMode.Scroll); };
            menu.Items.Add(scroll);
            _hotkeyItems.Add(scroll);

            ToolStripMenuItem pin = new ToolStripMenuItem("贴图（剪贴板图片）");
            pin.Click += delegate { DoPinClipboard(); };
            menu.Items.Add(pin);
            _hotkeyItems.Add(pin);

            ToolStripMenuItem color = new ToolStripMenuItem("取色并复制色值");
            color.Click += delegate { DoColorPick(); };
            menu.Items.Add(color);
            _hotkeyItems.Add(color);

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
            _tray.DoubleClick += delegate { ShowSettings(); };
        }

        private void RefreshMenuText()
        {
            AppSettings cfg = AppSettings.Current;
            if (_hotkeyItems.Count == 4)
            {
                _hotkeyItems[0].Text = "区域截图    " + cfg.CaptureHotkey;
                _hotkeyItems[1].Text = "滚动长截图    " + cfg.ScrollHotkey;
                _hotkeyItems[2].Text = "贴图（剪贴板图片）    " + cfg.PinHotkey;
                _hotkeyItems[3].Text = "取色并复制色值    " + cfg.ColorHotkey;
            }
        }

        private void RegisterAll()
        {
            if (_registered)
            {
                NativeMethods.UnregisterHotKey(Handle, IdCapture);
                NativeMethods.UnregisterHotKey(Handle, IdPin);
                NativeMethods.UnregisterHotKey(Handle, IdScroll);
                NativeMethods.UnregisterHotKey(Handle, IdColor);
                _registered = false;
            }

            AppSettings cfg = AppSettings.Current;
            List<string> failed = new List<string>();

            HotkeyDef cap = HotkeyDef.Parse(cfg.CaptureHotkey);
            HotkeyDef pin = HotkeyDef.Parse(cfg.PinHotkey);
            HotkeyDef scroll = HotkeyDef.Parse(cfg.ScrollHotkey);
            HotkeyDef color = HotkeyDef.Parse(cfg.ColorHotkey);

            if (!cap.Register(Handle, IdCapture)) failed.Add("区域截图 " + cfg.CaptureHotkey);
            if (!pin.Register(Handle, IdPin)) failed.Add("贴图 " + cfg.PinHotkey);
            if (!scroll.Register(Handle, IdScroll)) failed.Add("长截图 " + cfg.ScrollHotkey);
            if (!color.Register(Handle, IdColor)) failed.Add("取色 " + cfg.ColorHotkey);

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
                case IdColor: DoColorPick(); break;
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
                screen = ScreenCapture.CaptureVirtualScreen(out bounds);

                using (CaptureOverlay overlay = new CaptureOverlay(screen, bounds, mode))
                {
                    screen = null; // 交给 overlay 释放

                    overlay.ShowDialog();

                    if (!overlay.Confirmed) return;

                    if (mode == CaptureMode.Rect)
                    {
                        EditorForm editor = new EditorForm(overlay.SelectedBitmap);
                        editor.Show();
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

        private void DoColorPick()
        {
            try
            {
                Color c = ScreenCapture.GetScreenPixel(Cursor.Position);
                string hex = ScreenCapture.ToHex(c);
                Clipboard.SetText(hex);
                Toast("已复制色值 " + hex + "（R" + c.R + " G" + c.G + " B" + c.B + "）");
            }
            catch (Exception ex)
            {
                Toast("取色失败：" + ex.Message);
            }
        }

        private void ShowSettings()
        {
            using (SettingsForm f = new SettingsForm())
            {
                if (f.ShowDialog() == DialogResult.OK)
                {
                    RegisterAll();
                    Toast("设置已保存，热键已重新注册。");
                }
            }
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
