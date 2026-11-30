using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>
    /// 设置窗：左列是快捷键，右列集中放没有快捷键的功能，按「顶部挂载 / 贴图与常规」分组。
    /// </summary>
    internal sealed class SettingsForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(30, 136, 229);
        private static readonly Color Muted = Color.FromArgb(120, 120, 126);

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
        private readonly CheckBox _pinTopMost = new CheckBox();
        private readonly NumericUpDown _opacity = new NumericUpDown();
        private readonly NumericUpDown _mountWidth = new NumericUpDown();
        private readonly NumericUpDown _mountMaxHeight = new NumericUpDown();
        private readonly NumericUpDown _mountExpandDelay = new NumericUpDown();
        private readonly NumericUpDown _mountCollapseDelay = new NumericUpDown();
        private readonly CheckBox _mountTile = new CheckBox();
        private readonly CheckBox _mountTopMost = new CheckBox();

        public SettingsForm()
        {
            Text = "SnapPin 设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(1000, 700);
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = Color.FromArgb(250, 250, 252);

            AppSettings cfg = AppSettings.Current;

            TableLayoutPanel shell = new TableLayoutPanel();
            shell.Dock = DockStyle.Fill;
            shell.Padding = new Padding(16, 12, 16, 10);
            shell.ColumnCount = 1;
            shell.RowCount = 2;
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 52f));
            Controls.Add(shell);

            TableLayoutPanel content = new TableLayoutPanel();
            content.Dock = DockStyle.Fill;
            content.ColumnCount = 2;
            content.RowCount = 1;
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            shell.Controls.Add(content, 0, 0);

            TableLayoutPanel left = NewColumn();
            left.Margin = new Padding(0, 0, 12, 0);
            content.Controls.Add(left, 0, 0);

            TableLayoutPanel right = NewColumn();
            right.Margin = new Padding(12, 0, 0, 0);
            content.Controls.Add(right, 1, 0);

            // ── 左列：所有快捷键 ──
            int row = 0;
            AddSection(left, row++, "全局热键", true);
            AddHotkeyRow(left, row++, "区域截图热键", _captureBox, cfg.CaptureHotkey);
            AddHotkeyRow(left, row++, "贴图热键（剪贴板）", _pinBox, cfg.PinHotkey);
            AddHotkeyRow(left, row++, "长截图热键", _scrollBox, cfg.ScrollHotkey);
            AddHotkeyRow(left, row++, "取色热键", _colorBox, cfg.ColorHotkey);
            AddHotkeyRow(left, row++, "屏幕标尺热键", _rulerBox, cfg.RulerHotkey);
            AddHotkeyRow(left, row++, "放大镜热键", _magnifierBox, cfg.MagnifierHotkey);
            AddHotkeyRow(left, row++, "鼠标穿透热键", _passThroughBox, cfg.PassThroughHotkey);
            AddHint(left, row++, "点进热键框后直接按组合键，例如 F1、Ctrl+Alt+A。");

            AddSection(left, row++, "截图 / 编辑窗口快捷键", false);
            AddHotkeyRow(left, row++, "复制到剪贴板", _editorCopyBox, cfg.EditorCopyHotkey);
            AddHotkeyRow(left, row++, "保存到文件", _editorSaveBox, cfg.EditorSaveHotkey);
            AddHotkeyRow(left, row++, "贴到屏幕", _editorPinBox, cfg.EditorPinHotkey);
            AddHotkeyRow(left, row++, "复制为图片文件", _editorCopyFileBox, cfg.EditorCopyFileHotkey);
            AddHotkeyRow(left, row++, "撤销", _editorUndoBox, cfg.EditorUndoHotkey);
            AddHotkeyRow(left, row++, "重做", _editorRedoBox, cfg.EditorRedoHotkey);
            AddHotkeyRow(left, row++, "吸管取色", _editorEyedropperBox, cfg.EditorEyedropperHotkey);
            AddHint(left, row++, "点右侧的小 × 可清除该项快捷键；留空表示禁用该快捷键。");

            // ── 右列：没有快捷键的功能 ──
            row = 0;
            AddSection(right, row++, "顶部挂载", true);
            AddHint(right, row++, "挂载后默认只露一条窄边，鼠标移入展开；下列功能没有快捷键，集中在这里配置。");

            _mountWidth.Minimum = 140;
            _mountWidth.Maximum = 520;
            _mountWidth.Increment = 20;
            _mountWidth.Value = Math.Max(140, Math.Min(520, cfg.MountWidth));
            AddNumberRow(right, row++, "默认缩略图宽度", _mountWidth, "px");

            _mountMaxHeight.Minimum = 120;
            _mountMaxHeight.Maximum = 600;
            _mountMaxHeight.Increment = 20;
            _mountMaxHeight.Value = Math.Max(120, Math.Min(600, cfg.MountMaxHeight));
            AddNumberRow(right, row++, "展开最大高度", _mountMaxHeight, "px");

            _mountExpandDelay.Minimum = 0;
            _mountExpandDelay.Maximum = 800;
            _mountExpandDelay.Increment = 20;
            _mountExpandDelay.Value = Math.Max(0, Math.Min(800, cfg.MountExpandDelay));
            AddNumberRow(right, row++, "悬停展开延迟", _mountExpandDelay, "ms，0 为立即");

            _mountCollapseDelay.Minimum = 100;
            _mountCollapseDelay.Maximum = 3000;
            _mountCollapseDelay.Increment = 50;
            _mountCollapseDelay.Value = Math.Max(100, Math.Min(3000, cfg.MountCollapseDelay));
            AddNumberRow(right, row++, "自动收起延迟", _mountCollapseDelay, "ms");

            _mountTile.AutoSize = true;
            _mountTile.Text = "多个挂载自动平铺";
            _mountTile.Checked = cfg.MountAutoTile;
            _mountTile.Margin = new Padding(0, 2, 24, 2);
            _mountTopMost.AutoSize = true;
            _mountTopMost.Text = "挂载总在最前";
            _mountTopMost.Checked = cfg.MountTopMost;
            _mountTopMost.Margin = new Padding(0, 2, 0, 2);
            AddCheckRow(right, row++, _mountTile, _mountTopMost);

            AddSection(right, row++, "贴图与常规", false);
            AddHint(right, row++, "以下是常用但没有独立快捷键的选项。");

            Label opacityLabel = new Label();
            opacityLabel.Text = "贴图初始透明度 %";
            opacityLabel.AutoSize = true;
            opacityLabel.Anchor = AnchorStyles.Left;
            opacityLabel.Margin = new Padding(0, 7, 12, 0);
            right.Controls.Add(opacityLabel, 0, row);

            _opacity.Minimum = 20;
            _opacity.Maximum = 100;
            _opacity.Value = Math.Max(20, Math.Min(100, cfg.PinOpacity));
            _opacity.Width = 84;
            _opacity.Anchor = AnchorStyles.Left;
            _opacity.Margin = new Padding(0, 4, 0, 4);
            right.Controls.Add(_opacity, 1, row);
            row++;

            _pinTopMost.AutoSize = true;
            _pinTopMost.Text = "贴图默认总在最前";
            _pinTopMost.Checked = cfg.PinTopMost;
            _pinTopMost.Margin = new Padding(0, 2, 0, 2);
            AddCheckRow(right, row++, _pinTopMost);

            _autoStart.AutoSize = true;
            _autoStart.Text = "开机自动启动";
            _autoStart.Checked = cfg.AutoStart;
            _autoStart.Margin = new Padding(0, 2, 24, 2);
            _captureCursor.AutoSize = true;
            _captureCursor.Text = "截图包含鼠标指针";
            _captureCursor.Checked = cfg.CaptureCursor;
            _captureCursor.Margin = new Padding(0, 2, 0, 2);
            AddCheckRow(right, row++, _autoStart, _captureCursor);

            AddDirRow(right, row++);

            // ── 底部按钮 ──
            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Fill;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.WrapContents = false;
            buttons.Padding = new Padding(0, 8, 0, 0);

            Button ok = new Button();
            ok.Size = new Size(88, 32);
            ok.Text = "保存";
            ok.FlatStyle = FlatStyle.Flat;
            ok.FlatAppearance.BorderSize = 0;
            ok.BackColor = Accent;
            ok.ForeColor = Color.White;
            ok.Margin = new Padding(8, 0, 0, 0);
            ok.Click += delegate { SaveAndClose(); };
            buttons.Controls.Add(ok);

            Button cancel = new Button();
            cancel.Size = new Size(70, 32);
            cancel.Text = "取消";
            cancel.FlatStyle = FlatStyle.Flat;
            cancel.FlatAppearance.BorderColor = Color.FromArgb(180, 180, 186);
            cancel.Margin = new Padding(0);
            cancel.Click += delegate
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };
            buttons.Controls.Add(cancel);

            shell.Controls.Add(buttons, 0, 1);

            AcceptButton = null;
            CancelButton = cancel;
        }

        private TableLayoutPanel NewColumn()
        {
            TableLayoutPanel table = new TableLayoutPanel();
            table.Dock = DockStyle.Fill;
            table.ColumnCount = 3;
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126f));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32f));
            table.RowCount = 24;
            for (int i = 0; i < 24; i++)
                table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            return table;
        }

        private void AddSection(TableLayoutPanel table, int row, string text, bool first)
        {
            Label section = new Label();
            section.Text = text;
            section.Font = new Font(Font, FontStyle.Bold);
            section.AutoSize = true;
            section.ForeColor = Color.FromArgb(38, 40, 46);
            section.Margin = new Padding(0, first ? 0 : 16, 0, 4);
            table.Controls.Add(section, 0, row);
            table.SetColumnSpan(section, 3);
        }

        private void AddHint(TableLayoutPanel table, int row, string text)
        {
            Label tip = new Label();
            tip.Text = text;
            tip.AutoSize = true;
            tip.ForeColor = Muted;
            tip.MaximumSize = new Size(430, 0);
            tip.Margin = new Padding(0, 2, 0, 8);
            table.Controls.Add(tip, 0, row);
            table.SetColumnSpan(tip, 3);
        }

        private void AddNumberRow(TableLayoutPanel table, int row, string text, NumericUpDown box, string suffix)
        {
            Label label = new Label();
            label.Text = text;
            label.AutoSize = true;
            label.Anchor = AnchorStyles.Left;
            label.Margin = new Padding(0, 7, 10, 0);
            table.Controls.Add(label, 0, row);

            FlowLayoutPanel wrap = new FlowLayoutPanel();
            wrap.AutoSize = true;
            wrap.WrapContents = false;
            wrap.Anchor = AnchorStyles.Left;
            wrap.Margin = new Padding(0, 3, 0, 3);

            box.Width = 80;
            box.Margin = new Padding(0, 2, 6, 2);
            wrap.Controls.Add(box);

            Label unit = new Label();
            unit.Text = suffix;
            unit.AutoSize = true;
            unit.ForeColor = Muted;
            unit.Margin = new Padding(0, 8, 0, 0);
            wrap.Controls.Add(unit);

            table.Controls.Add(wrap, 1, row);
        }

        private void AddCheckRow(TableLayoutPanel table, int row, params CheckBox[] boxes)
        {
            FlowLayoutPanel wrap = new FlowLayoutPanel();
            wrap.AutoSize = true;
            wrap.WrapContents = false;
            wrap.Anchor = AnchorStyles.Left;
            wrap.Margin = new Padding(0, 4, 0, 4);
            for (int i = 0; i < boxes.Length; i++) wrap.Controls.Add(boxes[i]);
            table.Controls.Add(wrap, 0, row);
            table.SetColumnSpan(wrap, 3);
        }

        private void AddHotkeyRow(TableLayoutPanel table, int row, string text, TextBox box, string value)
        {
            Label label = new Label();
            label.Text = text;
            label.AutoSize = true;
            label.Anchor = AnchorStyles.Left;
            label.Margin = new Padding(0, 7, 10, 0);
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

        private void AddDirRow(TableLayoutPanel table, int row)
        {
            Label label = new Label();
            label.Text = "图片保存目录";
            label.AutoSize = true;
            label.Anchor = AnchorStyles.Left;
            label.Margin = new Padding(0, 8, 10, 0);
            table.Controls.Add(label, 0, row);

            _dirBox.Width = 280;
            _dirBox.Margin = new Padding(0, 4, 6, 4);
            _dirBox.Text = AppSettings.Current.SaveDir;

            Button browse = new Button();
            browse.Text = "浏览…";
            browse.Size = new Size(66, 26);
            browse.Margin = new Padding(0, 3, 0, 3);
            browse.Click += delegate
            {
                using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                {
                    dlg.SelectedPath = _dirBox.Text;
                    if (dlg.ShowDialog(this) == DialogResult.OK) _dirBox.Text = dlg.SelectedPath;
                }
            };

            FlowLayoutPanel wrap = new FlowLayoutPanel();
            wrap.AutoSize = true;
            wrap.WrapContents = false;
            wrap.Anchor = AnchorStyles.Left;
            wrap.Margin = new Padding(0, 2, 0, 2);
            wrap.Controls.Add(_dirBox);
            wrap.Controls.Add(browse);
            table.Controls.Add(wrap, 1, row);
            table.SetColumnSpan(wrap, 2);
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

            cfg.MountWidth = (int)_mountWidth.Value;
            cfg.MountMaxHeight = (int)_mountMaxHeight.Value;
            cfg.MountExpandDelay = (int)_mountExpandDelay.Value;
            cfg.MountCollapseDelay = (int)_mountCollapseDelay.Value;
            cfg.MountAutoTile = _mountTile.Checked;
            cfg.MountTopMost = _mountTopMost.Checked;

            cfg.PinTopMost = _pinTopMost.Checked;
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
