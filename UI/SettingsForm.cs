using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>
    /// 设置窗：顶部标签分页，每一类功能一个独立页面（常规 / 快捷键 / 挂载 / 贴图 / 关于）。
    /// </summary>
    internal sealed class SettingsForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(30, 136, 229);
        private static readonly Color Muted = Color.FromArgb(120, 120, 126);
        private static readonly Color PageBack = Color.FromArgb(250, 250, 252);
        private static readonly Color TabStripBack = Color.FromArgb(243, 245, 248);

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

        private readonly List<Button> _tabButtons = new List<Button>();
        private readonly List<Panel> _pages = new List<Panel>();
        private readonly Panel _header = new Panel();
        private readonly Panel _pageHost = new Panel();
        private readonly Panel _underline = new Panel();

        public SettingsForm()
        {
            Text = "SnapPin 设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(780, 680);
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = PageBack;

            BuildShell();
            BuildGeneralPage();
            BuildHotkeyPage();
            BuildMountPage();
            BuildPinPage();
            BuildAboutPage();
            SetPage(0);

            AcceptButton = null;
            CancelButton = null;
        }

        private void BuildShell()
        {
            Panel footer = new Panel();
            footer.Dock = DockStyle.Bottom;
            footer.Height = 58;
            footer.BackColor = Color.FromArgb(249, 250, 252);
            Controls.Add(footer);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Fill;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.WrapContents = false;
            buttons.Padding = new Padding(0, 12, 18, 0);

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

            footer.Controls.Add(buttons);
            CancelButton = cancel;

            _header.Dock = DockStyle.Top;
            _header.Height = 46;
            _header.BackColor = TabStripBack;
            Controls.Add(_header);

            FlowLayoutPanel tabs = new FlowLayoutPanel();
            tabs.Dock = DockStyle.Fill;
            tabs.Padding = new Padding(14, 0, 0, 0);
            tabs.WrapContents = false;
            _header.Controls.Add(tabs);

            string[] names = { "常规", "快捷键", "挂载", "贴图", "关于" };
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                Button tab = new Button();
                tab.Width = 92;
                tab.Height = 44;
                tab.Text = names[i];
                tab.FlatStyle = FlatStyle.Flat;
                tab.FlatAppearance.BorderSize = 0;
                tab.FlatAppearance.MouseOverBackColor = Color.FromArgb(234, 240, 248);
                tab.BackColor = Color.Transparent;
                tab.ForeColor = Color.FromArgb(62, 66, 74);
                tab.Font = new Font(Font.FontFamily, 9.5f);
                tab.Margin = new Padding(0, 0, 2, 0);
                tab.Cursor = Cursors.Hand;
                tab.Click += delegate { SetPage(index); };
                tabs.Controls.Add(tab);
                _tabButtons.Add(tab);
            }

            _underline.Height = 3;
            _underline.BackColor = Accent;
            _header.Controls.Add(_underline);
            _underline.BringToFront();

            Panel line = new Panel();
            line.Dock = DockStyle.Bottom;
            line.Height = 1;
            line.BackColor = Color.FromArgb(220, 224, 230);

            _pageHost.Dock = DockStyle.Fill;
            _pageHost.BackColor = PageBack;
            _pageHost.Padding = new Padding(18, 14, 18, 0);
            Controls.Add(_pageHost);
            _pageHost.BringToFront();

            line.Parent = _pageHost;
            line.Dock = DockStyle.Top;
        }

        private TableLayoutPanel NewPage(out Panel page)
        {
            page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = PageBack;
            page.AutoScroll = true;
            page.Visible = false;
            _pageHost.Controls.Add(page);
            _pages.Add(page);

            TableLayoutPanel table = new TableLayoutPanel();
            table.Dock = DockStyle.Top;
            table.AutoSize = true;
            table.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            table.ColumnCount = 3;
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150f));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78f));
            table.RowCount = 24;
            for (int i = 0; i < 24; i++)
                table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.Controls.Add(table);
            return table;
        }

        private void SetPage(int index)
        {
            for (int i = 0; i < _pages.Count; i++)
                _pages[i].Visible = i == index;

            for (int i = 0; i < _tabButtons.Count; i++)
            {
                Button tab = _tabButtons[i];
                bool active = i == index;
                tab.ForeColor = active ? Accent : Color.FromArgb(62, 66, 74);
                tab.Font = new Font(Font.FontFamily, 9.5f, active ? FontStyle.Bold : FontStyle.Regular);
            }

            Button target = _tabButtons[index];
            _underline.Left = target.Left + 10;
            _underline.Width = target.Width - 20;
            _underline.Top = _header.Height - 3;
            _underline.BringToFront();
        }

        private void BuildGeneralPage()
        {
            Panel page;
            TableLayoutPanel t = NewPage(out page);

            int row = 0;
            AddSection(t, row++, "启动与截图", true);

            _autoStart.AutoSize = true;
            _autoStart.Text = "开机自动启动";
            _autoStart.Checked = AppSettings.Current.AutoStart;
            _autoStart.Margin = new Padding(0, 2, 30, 2);
            _captureCursor.AutoSize = true;
            _captureCursor.Text = "截图时包含鼠标指针";
            _captureCursor.Checked = AppSettings.Current.CaptureCursor;
            _captureCursor.Margin = new Padding(0, 2, 0, 2);
            AddCheckRow(t, row++, _autoStart, _captureCursor);

            AddSection(t, row++, "图片保存目录", false);
            AddDirRow(t, row++);
            AddHint(t, row++, "截图保存和「另存为」默认打开这个目录。");

            AddSection(t, row++, "配置文件", false);
            Label ini = new Label();
            ini.AutoSize = true;
            ini.ForeColor = Muted;
            ini.MaximumSize = new Size(520, 0);
            ini.Text = "设置保存在 %APPDATA%\\SnapPin\\settings.ini，可直接备份或复制到其他电脑。";
            ini.Margin = new Padding(0, 2, 0, 6);
            t.Controls.Add(ini, 0, row);
            t.SetColumnSpan(ini, 3);
        }

        private void BuildHotkeyPage()
        {
            Panel page;
            TableLayoutPanel t = NewPage(out page);
            page.AutoScroll = true;

            int row = 0;
            AddSection(t, row++, "全局热键", true);
            AddHotkeyRow(t, row++, "区域截图热键", _captureBox, AppSettings.Current.CaptureHotkey);
            AddHotkeyRow(t, row++, "贴图热键（剪贴板）", _pinBox, AppSettings.Current.PinHotkey);
            AddHotkeyRow(t, row++, "长截图热键", _scrollBox, AppSettings.Current.ScrollHotkey);
            AddHotkeyRow(t, row++, "取色热键", _colorBox, AppSettings.Current.ColorHotkey);
            AddHotkeyRow(t, row++, "屏幕标尺热键", _rulerBox, AppSettings.Current.RulerHotkey);
            AddHotkeyRow(t, row++, "放大镜热键", _magnifierBox, AppSettings.Current.MagnifierHotkey);
            AddHotkeyRow(t, row++, "鼠标穿透热键", _passThroughBox, AppSettings.Current.PassThroughHotkey);
            AddHint(t, row++, "点进热键框后直接按组合键，例如 F1、Ctrl+Alt+A。");

            AddSection(t, row++, "截图 / 编辑窗口快捷键", false);
            AddHotkeyRow(t, row++, "复制到剪贴板", _editorCopyBox, AppSettings.Current.EditorCopyHotkey);
            AddHotkeyRow(t, row++, "保存到文件", _editorSaveBox, AppSettings.Current.EditorSaveHotkey);
            AddHotkeyRow(t, row++, "贴到屏幕", _editorPinBox, AppSettings.Current.EditorPinHotkey);
            AddHotkeyRow(t, row++, "复制为图片文件", _editorCopyFileBox, AppSettings.Current.EditorCopyFileHotkey);
            AddHotkeyRow(t, row++, "撤销", _editorUndoBox, AppSettings.Current.EditorUndoHotkey);
            AddHotkeyRow(t, row++, "重做", _editorRedoBox, AppSettings.Current.EditorRedoHotkey);
            AddHotkeyRow(t, row++, "吸管取色", _editorEyedropperBox, AppSettings.Current.EditorEyedropperHotkey);
            AddHint(t, row++, "点右侧的小 × 可清除该项快捷键；留空表示禁用该快捷键。");
        }

        private void BuildMountPage()
        {
            Panel page;
            TableLayoutPanel t = NewPage(out page);

            int row = 0;
            AddSection(t, row++, "顶部挂载", true);
            AddHint(t, row++, "挂载后默认只露一条窄边，鼠标移入展开缩略图；开启鼠标穿透后仍可悬停查看，但点击会落到下层。");

            AppSettings cfg = AppSettings.Current;

            _mountWidth.Minimum = 140;
            _mountWidth.Maximum = 520;
            _mountWidth.Increment = 20;
            _mountWidth.Value = Math.Max(140, Math.Min(520, cfg.MountWidth));
            AddNumberRow(t, row++, "默认缩略图宽度", _mountWidth, "px");

            _mountMaxHeight.Minimum = 120;
            _mountMaxHeight.Maximum = 600;
            _mountMaxHeight.Increment = 20;
            _mountMaxHeight.Value = Math.Max(120, Math.Min(600, cfg.MountMaxHeight));
            AddNumberRow(t, row++, "展开最大高度", _mountMaxHeight, "px");

            _mountExpandDelay.Minimum = 0;
            _mountExpandDelay.Maximum = 800;
            _mountExpandDelay.Increment = 20;
            _mountExpandDelay.Value = Math.Max(0, Math.Min(800, cfg.MountExpandDelay));
            AddNumberRow(t, row++, "悬停展开延迟", _mountExpandDelay, "ms，0 为立即");

            _mountCollapseDelay.Minimum = 100;
            _mountCollapseDelay.Maximum = 3000;
            _mountCollapseDelay.Increment = 50;
            _mountCollapseDelay.Value = Math.Max(100, Math.Min(3000, cfg.MountCollapseDelay));
            AddNumberRow(t, row++, "自动收起延迟", _mountCollapseDelay, "ms");

            _mountTile.AutoSize = true;
            _mountTile.Text = "多个挂载自动平铺";
            _mountTile.Checked = cfg.MountAutoTile;
            _mountTile.Margin = new Padding(0, 2, 30, 2);
            _mountTopMost.AutoSize = true;
            _mountTopMost.Text = "挂载总在最前";
            _mountTopMost.Checked = cfg.MountTopMost;
            _mountTopMost.Margin = new Padding(0, 2, 0, 2);
            AddCheckRow(t, row++, _mountTile, _mountTopMost);

            AddHint(t, row++, "关闭自动平铺后，多个挂载会叠放在屏幕顶部中央。");
        }

        private void BuildPinPage()
        {
            Panel page;
            TableLayoutPanel t = NewPage(out page);

            int row = 0;
            AddSection(t, row++, "贴图", true);

            Label opacityLabel = new Label();
            opacityLabel.Text = "初始透明度 %";
            opacityLabel.AutoSize = true;
            opacityLabel.Anchor = AnchorStyles.Left;
            opacityLabel.Margin = new Padding(0, 7, 10, 0);
            t.Controls.Add(opacityLabel, 0, row);

            _opacity.Minimum = 20;
            _opacity.Maximum = 100;
            _opacity.Value = Math.Max(20, Math.Min(100, AppSettings.Current.PinOpacity));
            _opacity.Width = 84;
            _opacity.Anchor = AnchorStyles.Left;
            _opacity.Margin = new Padding(0, 4, 0, 4);
            t.Controls.Add(_opacity, 1, row);
            row++;

            _pinTopMost.AutoSize = true;
            _pinTopMost.Text = "贴图默认总在最前";
            _pinTopMost.Checked = AppSettings.Current.PinTopMost;
            _pinTopMost.Margin = new Padding(0, 2, 0, 2);
            AddCheckRow(t, row++, _pinTopMost);

            AddHint(t, row++, "滚轮缩放、Ctrl+滚轮调透明度、双击关闭等操作在贴图上直接使用，不需要额外设置。");
        }

        private void BuildAboutPage()
        {
            Panel page;
            TableLayoutPanel t = NewPage(out page);

            int row = 0;
            AddSection(t, row++, "SnapPin", true);

            PictureBox icon = new PictureBox();
            icon.SizeMode = PictureBoxSizeMode.Zoom;
            icon.Size = new Size(72, 72);
            icon.MinimumSize = new Size(72, 72);
            icon.Margin = new Padding(0, 4, 18, 4);
            try
            {
                using (System.IO.Stream stream = Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream("SnapPin.Assets.app.ico"))
                {
                    if (stream != null)
                    {
                        using (Icon app = new Icon(stream, 64, 64))
                            icon.Image = app.ToBitmap();
                    }
                }
                if (icon.Image == null)
                {
                    using (Icon app = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
                    {
                        if (app != null) icon.Image = app.ToBitmap();
                    }
                }
            }
            catch
            {
            }
            t.Controls.Add(icon, 0, row);
            t.SetColumnSpan(icon, 1);

            FlowLayoutPanel info = new FlowLayoutPanel();
            info.FlowDirection = FlowDirection.TopDown;
            info.WrapContents = false;
            info.AutoSize = true;
            info.Margin = new Padding(0, 4, 0, 4);

            Label title = new Label();
            title.Text = "SnapPin 截图贴图";
            title.Font = new Font(Font.FontFamily, 14f, FontStyle.Bold);
            title.AutoSize = true;
            title.Margin = new Padding(0, 2, 0, 4);
            info.Controls.Add(title);

            Version version = Assembly.GetExecutingAssembly().GetName().Version;
            Label ver = new Label();
            ver.Text = "版本 " + version.ToString(3);
            ver.AutoSize = true;
            ver.ForeColor = Muted;
            ver.Margin = new Padding(0, 0, 0, 8);
            info.Controls.Add(ver);

            LinkLabel link = new LinkLabel();
            link.Text = "https://github.com/MYY114/SnapPin";
            link.AutoSize = true;
            link.LinkColor = Accent;
            link.ActiveLinkColor = Accent;
            link.Margin = new Padding(0);
            link.LinkClicked += delegate
            {
                try { System.Diagnostics.Process.Start(link.Text); } catch { }
            };
            info.Controls.Add(link);

            t.Controls.Add(info, 1, row);
            t.SetColumnSpan(info, 2);
            row++;

            AddSection(t, row++, "快捷键速查", false);

            string[,] keys = new string[,]
            {
                { "区域截图", AppSettings.Current.CaptureHotkey },
                { "剪贴板贴图", AppSettings.Current.PinHotkey },
                { "滚动长截图", AppSettings.Current.ScrollHotkey },
                { "取色 / 标尺 / 放大镜", AppSettings.Current.ColorHotkey + " / " + AppSettings.Current.RulerHotkey + " / " + AppSettings.Current.MagnifierHotkey },
                { "鼠标穿透", AppSettings.Current.PassThroughHotkey },
                { "复制 / 保存 / 贴图", AppSettings.Current.EditorCopyHotkey + " / " + AppSettings.Current.EditorSaveHotkey + " / " + AppSettings.Current.EditorPinHotkey },
                { "撤销 / 重做", AppSettings.Current.EditorUndoHotkey + " / " + AppSettings.Current.EditorRedoHotkey },
                { "吸管取色", AppSettings.Current.EditorEyedropperHotkey }
            };

            for (int i = 0; i < keys.GetLength(0); i++)
            {
                Label name = new Label();
                name.Text = keys[i, 0];
                name.AutoSize = true;
                name.ForeColor = Color.FromArgb(70, 74, 82);
                name.Margin = new Padding(0, 3, 10, 3);
                t.Controls.Add(name, 0, row);

                Label value = new Label();
                value.Text = string.IsNullOrEmpty(keys[i, 1]) ? "未设置" : keys[i, 1];
                value.AutoSize = true;
                value.ForeColor = Color.FromArgb(40, 44, 52);
                value.Margin = new Padding(0, 3, 0, 3);
                t.Controls.Add(value, 1, row);
                t.SetColumnSpan(value, 2);
                row++;
            }
        }

        private void AddSection(TableLayoutPanel table, int row, string text, bool first)
        {
            Label section = new Label();
            section.Text = text;
            section.Font = new Font(Font, FontStyle.Bold);
            section.AutoSize = true;
            section.ForeColor = Color.FromArgb(38, 40, 46);
            section.Margin = new Padding(0, first ? 0 : 16, 0, 6);
            table.Controls.Add(section, 0, row);
            table.SetColumnSpan(section, 3);
        }

        private void AddHint(TableLayoutPanel table, int row, string text)
        {
            Label tip = new Label();
            tip.Text = text;
            tip.AutoSize = true;
            tip.ForeColor = Muted;
            tip.MaximumSize = new Size(620, 0);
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

            box.Width = 84;
            box.Margin = new Padding(0, 2, 8, 2);
            wrap.Controls.Add(box);

            Label unit = new Label();
            unit.Text = suffix;
            unit.AutoSize = true;
            unit.ForeColor = Muted;
            unit.Margin = new Padding(0, 8, 0, 0);
            wrap.Controls.Add(unit);

            table.Controls.Add(wrap, 1, row);
            table.SetColumnSpan(wrap, 2);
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
            label.Margin = new Padding(0, 5, 10, 0);
            table.Controls.Add(label, 0, row);

            SetupHotkeyBox(box, value);
            box.Width = 300;
            box.Anchor = AnchorStyles.Left;
            table.Controls.Add(box, 1, row);

            Button clear = new Button();
            clear.Text = "×";
            clear.Size = new Size(24, 24);
            clear.Anchor = AnchorStyles.Left;
            clear.Margin = new Padding(6, 1, 0, 1);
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
            label.Text = "保存目录";
            label.AutoSize = true;
            label.Anchor = AnchorStyles.Left;
            label.Margin = new Padding(0, 8, 10, 0);
            table.Controls.Add(label, 0, row);

            _dirBox.Width = 400;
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
            box.Margin = new Padding(0, 2, 0, 2);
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
