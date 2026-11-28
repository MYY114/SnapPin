using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>设置窗：全局热键、截图/编辑快捷键、保存目录、开机启动、贴图初始透明度。</summary>
    internal sealed class SettingsForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(30, 136, 229);

        private readonly TextBox _captureBox = new TextBox();
        private readonly TextBox _pinBox = new TextBox();
        private readonly TextBox _scrollBox = new TextBox();
        private readonly TextBox _colorBox = new TextBox();
        private readonly TextBox _rulerBox = new TextBox();
        private readonly TextBox _magnifierBox = new TextBox();
        private readonly TextBox _passThroughBox = new TextBox();
        private readonly TextBox _editorCopyBox = new TextBox();
        private readonly TextBox _editorSaveBox = new TextBox();
        private readonly TextBox _editorPinBox = new TextBox();
        private readonly TextBox _editorCopyFileBox = new TextBox();
        private readonly TextBox _editorUndoBox = new TextBox();
        private readonly TextBox _editorRedoBox = new TextBox();
        private readonly TextBox _editorEyedropperBox = new TextBox();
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
            ClientSize = new Size(640, 740);
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = Color.FromArgb(250, 250, 252);

            AppSettings cfg = AppSettings.Current;

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(16, 14, 16, 14);
            root.ColumnCount = 3;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190f));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84f));
            root.RowCount = 24;
            for (int i = 0; i < 23; i++)
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46f));
            root.AutoScroll = true;
            root.HorizontalScroll.Enabled = false;
            Controls.Add(root);

            Label section = new Label();
            section.Text = "全局热键";
            section.Font = new Font(Font, FontStyle.Bold);
            section.AutoSize = true;
            section.Margin = new Padding(0, 0, 0, 4);
            root.Controls.Add(section, 0, 0);
            root.SetColumnSpan(section, 3);

            int row = 1;
            AddHotkeyRow(root, row++, "区域截图热键", _captureBox, cfg.CaptureHotkey);
            AddHotkeyRow(root, row++, "贴图热键（剪贴板图片）", _pinBox, cfg.PinHotkey);
            AddHotkeyRow(root, row++, "长截图热键", _scrollBox, cfg.ScrollHotkey);
            AddHotkeyRow(root, row++, "取色热键", _colorBox, cfg.ColorHotkey);
            AddHotkeyRow(root, row++, "屏幕标尺热键", _rulerBox, cfg.RulerHotkey);
            AddHotkeyRow(root, row++, "放大镜热键", _magnifierBox, cfg.MagnifierHotkey);
            AddHotkeyRow(root, row++, "鼠标穿透（贴图）", _passThroughBox, cfg.PassThroughHotkey);

            Label tip = new Label();
            tip.Text = "点进热键框后直接按组合键，例如 F1、Ctrl+Alt+A、Shift+Win+S。";
            tip.AutoSize = true;
            tip.ForeColor = Color.FromArgb(120, 120, 126);
            tip.Margin = new Padding(0, 4, 0, 6);
            root.Controls.Add(tip, 0, row);
            root.SetColumnSpan(tip, 3);
            row++;

            Label editorSection = new Label();
            editorSection.Text = "截图 / 编辑窗口快捷键";
            editorSection.Font = new Font(Font, FontStyle.Bold);
            editorSection.AutoSize = true;
            editorSection.Margin = new Padding(0, 4, 0, 4);
            root.Controls.Add(editorSection, 0, row);
            root.SetColumnSpan(editorSection, 3);
            row++;

            AddHotkeyRow(root, row++, "复制到剪贴板", _editorCopyBox, cfg.EditorCopyHotkey);
            AddHotkeyRow(root, row++, "保存到文件", _editorSaveBox, cfg.EditorSaveHotkey);
            AddHotkeyRow(root, row++, "贴到屏幕", _editorPinBox, cfg.EditorPinHotkey);
            AddHotkeyRow(root, row++, "复制为图片文件", _editorCopyFileBox, cfg.EditorCopyFileHotkey);
            AddHotkeyRow(root, row++, "撤销", _editorUndoBox, cfg.EditorUndoHotkey);
            AddHotkeyRow(root, row++, "重做", _editorRedoBox, cfg.EditorRedoHotkey);
            AddHotkeyRow(root, row++, "吸管取色", _editorEyedropperBox, cfg.EditorEyedropperHotkey);

            Label editorTip = new Label();
            editorTip.Text = "点右侧的小 × 可清除该项快捷键；留空表示禁用该快捷键。";
            editorTip.AutoSize = true;
            editorTip.ForeColor = Color.FromArgb(120, 120, 126);
            editorTip.Margin = new Padding(0, 4, 0, 6);
            root.Controls.Add(editorTip, 0, row);
            root.SetColumnSpan(editorTip, 3);
            row++;

            Label dirLabel = new Label();
            dirLabel.Text = "图片保存目录";
            dirLabel.AutoSize = true;
            dirLabel.Anchor = AnchorStyles.Left;
            dirLabel.Margin = new Padding(0, 8, 12, 0);
            root.Controls.Add(dirLabel, 0, row);

            _dirBox.Dock = DockStyle.Fill;
            _dirBox.Text = cfg.SaveDir;
            _dirBox.Margin = new Padding(0, 4, 8, 4);
            root.Controls.Add(_dirBox, 1, row);

            Button browse = new Button();
            browse.Text = "浏览…";
            browse.Dock = DockStyle.Fill;
            browse.Margin = new Padding(0, 4, 0, 4);
            browse.Click += delegate
            {
                using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                {
                    dlg.SelectedPath = _dirBox.Text;
                    if (dlg.ShowDialog(this) == DialogResult.OK) _dirBox.Text = dlg.SelectedPath;
                }
            };
            root.Controls.Add(browse, 2, row);
            row++;

            FlowLayoutPanel checks = new FlowLayoutPanel();
            checks.Dock = DockStyle.Fill;
            checks.AutoSize = true;
            checks.WrapContents = false;
            checks.Margin = new Padding(0, 6, 0, 0);
            _autoStart.AutoSize = true;
            _autoStart.Text = "开机自动启动";
            _autoStart.Checked = cfg.AutoStart;
            _autoStart.Margin = new Padding(0, 2, 30, 2);
            checks.Controls.Add(_autoStart);
            _captureCursor.AutoSize = true;
            _captureCursor.Text = "截图时包含鼠标指针";
            _captureCursor.Checked = cfg.CaptureCursor;
            _captureCursor.Margin = new Padding(0, 2, 0, 2);
            checks.Controls.Add(_captureCursor);
            root.Controls.Add(checks, 0, row);
            root.SetColumnSpan(checks, 3);
            row++;

            Label opacityLabel = new Label();
            opacityLabel.Text = "贴图初始透明度 %";
            opacityLabel.AutoSize = true;
            opacityLabel.Anchor = AnchorStyles.Left;
            opacityLabel.Margin = new Padding(0, 5, 12, 0);
            root.Controls.Add(opacityLabel, 0, row);

            _opacity.Minimum = 20;
            _opacity.Maximum = 100;
            _opacity.Value = Math.Max(20, Math.Min(100, cfg.PinOpacity));
            _opacity.Width = 90;
            _opacity.Anchor = AnchorStyles.Left;
            _opacity.Margin = new Padding(0, 4, 0, 4);
            root.Controls.Add(_opacity, 1, row);
            row++;

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Fill;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.WrapContents = false;
            buttons.Margin = new Padding(0, 6, 0, 0);

            Button ok = new Button();
            ok.Size = new Size(88, 32);
            ok.Text = "保存";
            ok.FlatStyle = FlatStyle.Flat;
            ok.FlatAppearance.BorderSize = 0;
            ok.BackColor = Accent;
            ok.ForeColor = Color.White;
            ok.Margin = new Padding(0, 0, 8, 0);
            ok.Click += delegate { SaveAndClose(); };
            buttons.Controls.Add(ok);

            Button cancel = new Button();
            cancel.Size = new Size(70, 32);
            cancel.Text = "取消";
            cancel.FlatStyle = FlatStyle.Flat;
            cancel.FlatAppearance.BorderColor = Color.FromArgb(180, 180, 186);
            cancel.Margin = new Padding(0, 0, 0, 0);
            cancel.Click += delegate
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };
            buttons.Controls.Add(cancel);

            root.Controls.Add(buttons, 0, row);
            root.SetColumnSpan(buttons, 3);

            AcceptButton = null;
            CancelButton = cancel;
        }

        private void AddHotkeyRow(TableLayoutPanel table, int row, string text, TextBox box, string value)
        {
            Label label = new Label();
            label.Text = text;
            label.AutoSize = true;
            label.Anchor = AnchorStyles.Left;
            label.Margin = new Padding(0, 7, 12, 0);
            table.Controls.Add(label, 0, row);

            SetupHotkeyBox(box, value);
            table.Controls.Add(box, 1, row);

            Button clear = new Button();
            clear.Text = "×";
            clear.Size = new Size(26, 26);
            clear.Anchor = AnchorStyles.Left;
            clear.Margin = new Padding(6, 3, 0, 3);
            clear.FlatStyle = FlatStyle.Flat;
            clear.FlatAppearance.BorderSize = 0;
            clear.FlatAppearance.MouseOverBackColor = Color.FromArgb(255, 235, 235);
            clear.BackColor = Color.Transparent;
            clear.ForeColor = Color.FromArgb(150, 150, 156);
            clear.Cursor = Cursors.Hand;
            clear.TabStop = false;
            clear.Click += delegate
            {
                box.Text = "";
                box.Focus();
            };
            table.Controls.Add(clear, 2, row);
        }

        private void SetupHotkeyBox(TextBox box, string value)
        {
            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(0, 4, 0, 4);
            box.Text = value;
            box.ReadOnly = true;
            box.ShortcutsEnabled = false;
            box.TextAlign = HorizontalAlignment.Left;
            box.KeyDown += HotkeyBoxKeyDown;
            box.Enter += delegate { box.BackColor = Color.FromArgb(232, 242, 254); };
            box.Leave += delegate { box.BackColor = SystemColors.Window; };
        }

        private void HotkeyBoxKeyDown(object sender, KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;

            TextBox box = (TextBox)sender;
            uint mods = ModifiersOf(e.Modifiers);
            Keys key = e.KeyCode;

            if (key == Keys.Back)
            {
                box.Text = "";
                return;
            }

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
            string[] texts = {
                _captureBox.Text.Trim(), _pinBox.Text.Trim(), _scrollBox.Text.Trim(),
                _colorBox.Text.Trim(), _rulerBox.Text.Trim(), _magnifierBox.Text.Trim(),
                _passThroughBox.Text.Trim(),
                _editorCopyBox.Text.Trim(), _editorSaveBox.Text.Trim(), _editorPinBox.Text.Trim(),
                _editorCopyFileBox.Text.Trim(), _editorUndoBox.Text.Trim(), _editorRedoBox.Text.Trim(),
                _editorEyedropperBox.Text.Trim()
            };
            string[] names = {
                "区域截图", "贴图", "长截图", "取色", "屏幕标尺", "放大镜", "鼠标穿透",
                "复制到剪贴板", "保存到文件", "贴到屏幕", "复制为图片文件", "撤销", "重做", "吸管取色"
            };

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i].Length == 0) continue;

                HotkeyDef def = HotkeyDef.Parse(texts[i]);
                if (def.Key == Keys.None)
                {
                    MessageBox.Show(names[i] + "热键无效，请重新录制，或点 × 清空。", "SnapPin",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                string signature = HotkeyDef.Format(def.Key, def.Mods);
                if (!seen.Add(signature))
                {
                    MessageBox.Show("热键重复了：" + signature + "，请换一个组合。", "SnapPin",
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
            cfg.PassThroughHotkey = texts[6];
            cfg.EditorCopyHotkey = texts[7];
            cfg.EditorSaveHotkey = texts[8];
            cfg.EditorPinHotkey = texts[9];
            cfg.EditorCopyFileHotkey = texts[10];
            cfg.EditorUndoHotkey = texts[11];
            cfg.EditorRedoHotkey = texts[12];
            cfg.EditorEyedropperHotkey = texts[13];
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
