using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>设置窗：四组全局热键（按键即录）、保存目录、开机启动、贴图初始透明度。</summary>
    internal sealed class SettingsForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(30, 136, 229);

        private readonly TextBox _captureBox = new TextBox();
        private readonly TextBox _pinBox = new TextBox();
        private readonly TextBox _scrollBox = new TextBox();
        private readonly TextBox _colorBox = new TextBox();
        private readonly TextBox _rulerBox = new TextBox();
        private readonly TextBox _magnifierBox = new TextBox();
        private readonly TextBox _dirBox = new TextBox();
        private readonly CheckBox _autoStart = new CheckBox();
        private readonly CheckBox _captureCursor = new CheckBox();
        private readonly NumericUpDown _opacity = new NumericUpDown();

        public SettingsForm()
        {
            Text = "SnapPin 设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(452, 396);
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = Color.FromArgb(250, 250, 252);

            AppSettings cfg = AppSettings.Current;

            AddLabel("区域截图热键", 18, 20);
            SetupHotkeyBox(_captureBox, 168, 16, cfg.CaptureHotkey);

            AddLabel("贴图热键（剪贴板图片）", 18, 54);
            SetupHotkeyBox(_pinBox, 168, 50, cfg.PinHotkey);

            AddLabel("长截图热键", 18, 88);
            SetupHotkeyBox(_scrollBox, 168, 84, cfg.ScrollHotkey);

            AddLabel("取色热键", 18, 122);
            SetupHotkeyBox(_colorBox, 168, 118, cfg.ColorHotkey);

            AddLabel("屏幕标尺热键", 18, 156);
            SetupHotkeyBox(_rulerBox, 168, 152, cfg.RulerHotkey);

            AddLabel("放大镜热键", 18, 190);
            SetupHotkeyBox(_magnifierBox, 168, 186, cfg.MagnifierHotkey);

            Label tip = new Label();
            tip.SetBounds(18, 224, 418, 20);
            tip.Text = "点进输入框后直接按组合键即可录制，例如 F1、Ctrl+Alt+A、Shift+Win+S";
            tip.ForeColor = Color.FromArgb(120, 120, 126);
            Controls.Add(tip);

            AddLabel("图片保存目录", 18, 256);
            _dirBox.SetBounds(120, 252, 240, 25);
            _dirBox.Text = cfg.SaveDir;
            Controls.Add(_dirBox);

            Button browse = new Button();
            browse.SetBounds(366, 251, 70, 27);
            browse.Text = "浏览…";
            browse.Click += delegate
            {
                using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                {
                    dlg.SelectedPath = _dirBox.Text;
                    if (dlg.ShowDialog(this) == DialogResult.OK) _dirBox.Text = dlg.SelectedPath;
                }
            };
            Controls.Add(browse);

            _autoStart.SetBounds(18, 290, 200, 24);
            _autoStart.Text = "开机自动启动";
            _autoStart.Checked = cfg.AutoStart;
            Controls.Add(_autoStart);

            _captureCursor.SetBounds(18, 316, 200, 24);
            _captureCursor.Text = "截图时包含鼠标指针";
            _captureCursor.Checked = cfg.CaptureCursor;
            Controls.Add(_captureCursor);

            AddLabel("贴图初始透明度 %", 240, 290);
            _opacity.SetBounds(360, 288, 76, 25);
            _opacity.Minimum = 20;
            _opacity.Maximum = 100;
            _opacity.Value = Math.Max(20, Math.Min(100, cfg.PinOpacity));
            Controls.Add(_opacity);

            Button ok = new Button();
            ok.SetBounds(272, 348, 88, 32);
            ok.Text = "保存";
            ok.FlatStyle = FlatStyle.Flat;
            ok.FlatAppearance.BorderSize = 0;
            ok.BackColor = Accent;
            ok.ForeColor = Color.White;
            ok.Click += delegate { SaveAndClose(); };
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.SetBounds(366, 348, 70, 32);
            cancel.Text = "取消";
            cancel.FlatStyle = FlatStyle.Flat;
            cancel.FlatAppearance.BorderColor = Color.FromArgb(180, 180, 186);
            cancel.Click += delegate
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };
            Controls.Add(cancel);

            AcceptButton = null;
            CancelButton = cancel;
        }

        private void AddLabel(string text, int x, int y)
        {
            Label label = new Label();
            label.SetBounds(x, y + 4, 160, 20);
            label.Text = text;
            Controls.Add(label);
        }

        private void SetupHotkeyBox(TextBox box, int x, int y, string value)
        {
            box.SetBounds(x, y, 150, 25);
            box.Text = value;
            box.ReadOnly = true;
            box.ShortcutsEnabled = false;
            box.KeyDown += HotkeyBoxKeyDown;
            box.Enter += delegate { box.BackColor = Color.FromArgb(232, 242, 254); };
            box.Leave += delegate { box.BackColor = SystemColors.Window; };
            Controls.Add(box);
        }

        private void HotkeyBoxKeyDown(object sender, KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;

            TextBox box = (TextBox)sender;
            uint mods = ModifiersOf(e.Modifiers);
            Keys key = e.KeyCode;

            if (key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu ||
                key == Keys.LWin || key == Keys.RWin)
            {
                box.Text = PrefixOf(mods);
                return;
            }

            box.Text = HotkeyDef.Format(key, mods);
        }

        private static uint ModifiersOf(Keys mods)
        {
            uint m = 0;
            if ((mods & Keys.Control) != 0) m |= NativeMethods.MOD_CONTROL;
            if ((mods & Keys.Alt) != 0) m |= NativeMethods.MOD_ALT;
            if ((mods & Keys.Shift) != 0) m |= NativeMethods.MOD_SHIFT;
            return m;
        }

        private static string PrefixOf(uint mods)
        {
            string s = "";
            if ((mods & NativeMethods.MOD_CONTROL) != 0) s += "Ctrl+";
            if ((mods & NativeMethods.MOD_ALT) != 0) s += "Alt+";
            if ((mods & NativeMethods.MOD_SHIFT) != 0) s += "Shift+";
            return s.TrimEnd('+');
        }

        private void SaveAndClose()
        {
            string[] texts = { _captureBox.Text.Trim(), _pinBox.Text.Trim(), _scrollBox.Text.Trim(),
                _colorBox.Text.Trim(), _rulerBox.Text.Trim(), _magnifierBox.Text.Trim() };
            string[] names = { "区域截图", "贴图", "长截图", "取色", "屏幕标尺", "放大镜" };

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < texts.Length; i++)
            {
                HotkeyDef def = HotkeyDef.Parse(texts[i]);
                if (def.Key == Keys.None || !texts[i].Contains(HotkeyDef.KeyName(def.Key)))
                {
                    MessageBox.Show(names[i] + "热键无效，请重新录制。", "SnapPin",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (!seen.Add(texts[i]))
                {
                    MessageBox.Show("热键重复了：" + texts[i] + "，请换一个组合。", "SnapPin",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }

            AppSettings cfg = AppSettings.Current;
            cfg.CaptureHotkey = texts[0];
            cfg.PinHotkey = texts[1];
            cfg.ScrollHotkey = texts[2];
            cfg.ColorHotkey = texts[3];
            cfg.RulerHotkey = texts[4];
            cfg.MagnifierHotkey = texts[5];
            cfg.SaveDir = _dirBox.Text.Trim();
            cfg.AutoStart = _autoStart.Checked;
            cfg.CaptureCursor = _captureCursor.Checked;
            cfg.PinOpacity = (int)_opacity.Value;
            cfg.Save();
            cfg.ApplyAutoStart();

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
