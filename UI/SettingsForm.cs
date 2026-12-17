using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace SnapPin
{
    internal sealed class SettingsForm : Form
    {
        private static readonly Color Accent = UiTheme.Accent;
        private static readonly Color Muted = UiTheme.Muted;
        private static readonly Color PageBack = Color.White;
        private static readonly string[] PageNames = { "常规", "快捷键", "顶部挂载", "贴图", "关于" };
        private static readonly string[] Descriptions = {
            "管理启动方式、截图选项和文件保存位置。",
            "选中输入框后直接按键。点击右侧的 × 可停用该快捷键。",
            "调整缩略图的尺寸、显示方式和悬停响应时间。",
            "设置新贴图的初始外观和置顶方式。",
            "查看版本信息和当前快捷键。"
        };
        private readonly Label _heading = new Label();
        private readonly Label _intro = new Label();
        private readonly Label _feedback = new Label();
        private readonly Font _section;
        private int _pageIndex;
        private Button _save;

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

        private readonly Font _tabFont, _activeTabFont;
        private readonly Font _keyFont = new Font("Segoe UI", 10f);
        private readonly List<Button> _tabButtons = new List<Button>();
        private readonly List<Panel> _pages = new List<Panel>();
        private readonly Panel _header = new Panel();
        private readonly Panel _pageHost = new Panel();

        public SettingsForm()
        {
            Text = "SnapPin 设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(834, work.Width - 24), Math.Min(634, work.Height - 58));
            Font = new Font("Microsoft YaHei UI", 9.5f);
            _section = new Font(Font.FontFamily, 10f, FontStyle.Bold);
            ForeColor = UiTheme.Ink;
            DoubleBuffered = true;
            _tabFont = new Font(Font.FontFamily, 9.5f);
            _activeTabFont = new Font(Font.FontFamily, 9.5f, FontStyle.Bold);
            BackColor = PageBack;

            BuildShell();
            BuildGeneralPage();
            BuildHotkeyPage();
            BuildMountPage();
            BuildPinPage();
            BuildAboutPage();
            SetPage(0);

        }

        private void BuildShell()
        {
            _header.Dock = DockStyle.Left;
            _header.Width = 174;
            _header.BackColor = UiTheme.Surface;
            Controls.Add(_header);
            var logo = new Label
            {
                Text = "SnapPin", Font = new Font("Segoe UI", 16, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft, Bounds = new Rectangle(56, 24, 112, 38)
            };
            _header.Controls.Add(logo);
            _header.Paint += (sender, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                UiTheme.Fill(g, new Rectangle(20, 28, 31, 31), 8, UiTheme.Ink);
                using (var p = new Pen(Color.White, 2.6f))
                {
                    p.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                    g.DrawLines(p, new[] { new Point(28, 42), new Point(28, 36), new Point(34, 36) });
                    g.DrawLines(p, new[] { new Point(37, 51), new Point(43, 51), new Point(43, 45) });
                }
                using (var p = new Pen(UiTheme.Line)) g.DrawLine(p, _header.Width - 1, 0, _header.Width - 1, _header.Height);
            };

            for (int i = 0; i < PageNames.Length; i++)
            {
                int index = i;
                var tab = new ActionButton
                {
                    Text = PageNames[i], NavIndex = i, Font = _tabFont,
                    Bounds = new Rectangle(12, 92 + 48 * i, 150, 41), TabIndex = i
                };
                tab.Click += delegate { SetPage(index); };
                _header.Controls.Add(tab);
                _tabButtons.Add(tab);
            }

            var main = new Panel { Dock = DockStyle.Fill, Padding = new Padding(30, 0, 30, 0) };
            Controls.Add(main);
            main.BringToFront();
            var title = new Panel { Dock = DockStyle.Top, Height = 100 };
            main.Controls.Add(title);
            _heading.Font = new Font(Font.FontFamily, 16, FontStyle.Bold);
            _heading.SetBounds(-2, 20, 400, 35);
            _intro.ForeColor = Muted;
            _intro.SetBounds(0, 59, 590, 26);
            title.Controls.Add(_heading);
            title.Controls.Add(_intro);

            var footer = new Panel { Dock = DockStyle.Bottom, Height = 72 };
            main.Controls.Add(footer);
            footer.Paint += (sender, e) => {
                using (var p = new Pen(UiTheme.Line)) e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            };
            var buttons = new FlowLayoutPanel {
                Dock = DockStyle.Right, Width = 208, FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false, Padding = new Padding(0, 18, 0, 0)
            };
            _save = new ActionButton { Text = "保存设置", Width = 104, Height = 36,
                Primary = true, Margin = new Padding(10, 0, 0, 0) };
            _save.Click += delegate { SaveAndClose(); };
            var cancel = new ActionButton { Text = "取消", Width = 78, Height = 36,
                Margin = Padding.Empty, DialogResult = DialogResult.Cancel };
            buttons.Controls.Add(_save);
            buttons.Controls.Add(cancel);
            footer.Controls.Add(buttons);
            CancelButton = cancel;
            _feedback.Text = "Ctrl + S   保存     ·     Esc   取消";
            _feedback.ForeColor = Muted;
            _feedback.Dock = DockStyle.Fill;
            _feedback.TextAlign = ContentAlignment.MiddleLeft;
            footer.Controls.Add(_feedback);
            _feedback.BringToFront();

            _pageHost.Dock = DockStyle.Fill;
            _pageHost.BackColor = PageBack;
            main.Controls.Add(_pageHost);
            _pageHost.BringToFront();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // 录制框优先接收用户要设置的组合键。
            if (!(ActiveControl is TextBox box && box.ReadOnly))
            {
                if (keyData == (Keys.Control | Keys.S)) { _save.PerformClick(); return true; }
                if (keyData == (Keys.Control | Keys.Tab) || keyData == (Keys.Control | Keys.Shift | Keys.Tab))
                {
                    int step = (keyData & Keys.Shift) == 0 ? 1 : -1;
                    SetPage((_pageIndex + step + _pages.Count) % _pages.Count);
                    _tabButtons[_pageIndex].Focus();
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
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
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 45f));
            table.RowCount = 24;
            for (int i = 0; i < 24; i++)
                table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.Controls.Add(table);
            return table;
        }

        private void SetPage(int index)
        {
            _pageIndex = index;
            _heading.Text = PageNames[index];
            _intro.Text = Descriptions[index];
            _pageHost.SuspendLayout();
            for (int i = 0; i < _pages.Count; i++)
            {
                bool active = i == index;
                _pages[i].Visible = active;
                Button tab = _tabButtons[i];
                tab.ForeColor = active ? Accent : UiTheme.Muted;
                tab.BackColor = active ? UiTheme.Selected : UiTheme.Surface;
                tab.Font = active ? _activeTabFont : _tabFont;
            }
            _pages[index].BringToFront();
            _pageHost.ResumeLayout(true);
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
            AddCheckRow(t, row++, _autoStart);
            AddCheckRow(t, row++, _captureCursor);

            AddSection(t, row++, "图片保存", false);
            AddDirRow(t, row++);
            AddHint(t, row++, "使用保存快捷键时，截图会自动存入此文件夹。");

            AddSection(t, row++, "配置文件", false);
            Label ini = new Label();
            ini.AutoSize = true;
            ini.ForeColor = Muted;
            ini.MaximumSize = new Size(520, 0);
            ini.Text = @"%APPDATA%\SnapPin\settings.ini";
            ini.Margin = new Padding(0, 2, 0, 6);
            t.Controls.Add(ini, 0, row);
            t.SetColumnSpan(ini, 3);
            row++;
            AddHint(t, row++, "将此文件复制到另一台电脑的相同位置，即可迁移设置。");
            var open = new ActionButton { Text = "打开配置文件夹", Size = new Size(138, 32), Margin = new Padding(0, 6, 0, 2) };
            open.Click += delegate
            {
                try
                {
                    string path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SnapPin");
                    System.IO.Directory.CreateDirectory(path);
                    System.Diagnostics.Process.Start("explorer.exe", "\"" + path + "\"");
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "无法打开配置文件夹"); }
            };
            t.Controls.Add(open, 0, row);
        }

        private void BuildHotkeyPage()
        {
            Panel page;
            TableLayoutPanel t = NewPage(out page);
            t.ColumnStyles.Clear();
            t.ColumnCount = 7;
            for (int i = 0; i < 2; i++)
            {
                if (i == 1) t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 26));
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 98));
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30));
            }
            AddSection(t, 0, "全局热键", true);
            var editor = new Label { Text = "编辑器快捷键", Font = _section, AutoSize = true,
                Margin = new Padding(0, 6, 0, 10) };
            t.Controls.Add(editor, 4, 0);
            t.SetColumnSpan(editor, 3);
            var cfg = AppSettings.Current;
            AddHotkeyRow(t, 1, "区域截图", _captureBox, cfg.CaptureHotkey);
            AddHotkeyRow(t, 2, "剪贴板贴图", _pinBox, cfg.PinHotkey);
            AddHotkeyRow(t, 3, "滚动长截图", _scrollBox, cfg.ScrollHotkey);
            AddHotkeyRow(t, 4, "取色器", _colorBox, cfg.ColorHotkey);
            AddHotkeyRow(t, 5, "屏幕标尺", _rulerBox, cfg.RulerHotkey);
            AddHotkeyRow(t, 6, "放大镜", _magnifierBox, cfg.MagnifierHotkey);
            AddHotkeyRow(t, 7, "鼠标穿透", _passThroughBox, cfg.PassThroughHotkey);
            AddHotkeyRow(t, 1, "复制图片", _editorCopyBox, cfg.EditorCopyHotkey, 4);
            AddHotkeyRow(t, 2, "保存文件", _editorSaveBox, cfg.EditorSaveHotkey, 4);
            AddHotkeyRow(t, 3, "贴到屏幕", _editorPinBox, cfg.EditorPinHotkey, 4);
            AddHotkeyRow(t, 4, "复制为文件", _editorCopyFileBox, cfg.EditorCopyFileHotkey, 4);
            AddHotkeyRow(t, 5, "撤销", _editorUndoBox, cfg.EditorUndoHotkey, 4);
            AddHotkeyRow(t, 6, "重做", _editorRedoBox, cfg.EditorRedoHotkey, 4);
            AddHotkeyRow(t, 7, "吸管取色", _editorEyedropperBox, cfg.EditorEyedropperHotkey, 4);
            var reset = new ActionButton { Text = "恢复默认快捷键", Size = new Size(146, 34),
                Margin = new Padding(0, 22, 0, 8) };
            reset.Click += delegate
            {
                var d = new AppSettings();
                _captureBox.Text = d.CaptureHotkey;
                _pinBox.Text = d.PinHotkey;
                _scrollBox.Text = d.ScrollHotkey;
                _colorBox.Text = d.ColorHotkey;
                _rulerBox.Text = d.RulerHotkey;
                _magnifierBox.Text = d.MagnifierHotkey;
                _passThroughBox.Text = d.PassThroughHotkey;
                _editorCopyBox.Text = d.EditorCopyHotkey;
                _editorSaveBox.Text = d.EditorSaveHotkey;
                _editorPinBox.Text = d.EditorPinHotkey;
                _editorCopyFileBox.Text = d.EditorCopyFileHotkey;
                _editorUndoBox.Text = d.EditorUndoHotkey;
                _editorRedoBox.Text = d.EditorRedoHotkey;
                _editorEyedropperBox.Text = d.EditorEyedropperHotkey;
                _feedback.Text = "已恢复默认快捷键，保存后生效";
            };
            t.Controls.Add(reset, 0, 8);
            t.SetColumnSpan(reset, 3);
        }

        private void BuildMountPage()
        {
            Panel page;
            TableLayoutPanel t = NewPage(out page);

            int row = 0;
            AddSection(t, row++, "缩略图", true);
            AddHint(t, row++, "鼠标移到屏幕顶部的窄边即可展开预览。开启穿透后仍能悬停查看。");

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

            AddSection(t, row++, "悬停与排列", false);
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
            AddSection(t, row++, "默认外观", true);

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

            AddSection(t, row++, "预览", false);
            var preview = new Panel { Size = new Size(370, 116), Margin = new Padding(0, 2, 0, 14), BackColor = UiTheme.Surface };
            preview.Paint += (sender, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                UiTheme.Fill(g, new Rectangle(24, 18, 156, 74), 8, UiTheme.Line);
                UiTheme.Fill(g, new Rectangle(40, 33, 78, 7), 3, Muted);
                UiTheme.Fill(g, new Rectangle(40, 52, 122, 5), 2, Color.White);
                UiTheme.Fill(g, new Rectangle(40, 65, 101, 5), 2, Color.White);
                int a = (int)(_opacity.Value * 255 / 100);
                UiTheme.Fill(g, new Rectangle(110, 28, 150, 72), 8, Color.FromArgb(a, Accent));
                TextRenderer.DrawText(g, _opacity.Value + "%", _section, new Point(286, 48), UiTheme.Ink);
            };
            _opacity.ValueChanged += delegate { preview.Invalidate(); };
            t.Controls.Add(preview, 0, row);
            t.SetColumnSpan(preview, 3);
            row++;
            AddHint(t, row++, "滚轮缩放图片，Ctrl + 滚轮调整透明度，双击关闭贴图。");
        }

        private void BuildAboutPage()
        {
            Panel page;
            TableLayoutPanel t = NewPage(out page);

            int row = 0;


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
            icon.Disposed += delegate { icon.Image?.Dispose(); };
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
            var infoVersion = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>();
            ver.Text = "版本 " + (infoVersion?.InformationalVersion.Split('+')[0] ?? version.ToString(3));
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
                { "吸管取色", AppSettings.Current.EditorEyedropperHotkey },
                { "识别文字", "Ctrl+Shift+O" },
                { "结束录屏", "F9" }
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
            section.Font = _section;
            section.AutoSize = true;
            section.ForeColor = UiTheme.Ink;
            section.Margin = new Padding(0, first ? 6 : 20, 0, 10);
            table.Controls.Add(section, 0, row);
            table.SetColumnSpan(section, 3);
        }

        private static void AddHint(TableLayoutPanel table, int row, string text)
        {
            Label tip = new Label();
            tip.Text = text;
            tip.AutoSize = true;
            tip.ForeColor = Muted;
            tip.MaximumSize = new Size(536, 0);
            tip.Margin = new Padding(0, 2, 0, 8);
            table.Controls.Add(tip, 0, row);
            table.SetColumnSpan(tip, 3);
        }

        private static void AddNumberRow(TableLayoutPanel table, int row, string text, NumericUpDown box, string suffix)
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

        private static void AddCheckRow(TableLayoutPanel table, int row, params CheckBox[] boxes)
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

        private void AddHotkeyRow(TableLayoutPanel table, int row, string text, TextBox box, string value, int column = 0)
        {
            Label label = new Label();
            label.Text = text;
            label.AutoSize = true;
            label.Anchor = AnchorStyles.Left;
            label.Margin = new Padding(0, 0, 4, 0);
            table.Controls.Add(label, column, row);

            SetupHotkeyBox(box, value);
            box.Width = 125;
            box.AccessibleName = text;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = UiTheme.Surface;
            box.ForeColor = UiTheme.Ink;
            box.Font = _keyFont;
            box.TextAlign = HorizontalAlignment.Center;
            box.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            var frame = new Panel
            {
                BackColor = UiTheme.Surface, Height = 32, Width = 132, Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = Padding.Empty, Padding = new Padding(6, 6, 6, 0), TabStop = false
            };
            box.Dock = DockStyle.Top;
            frame.Controls.Add(box);
            frame.MouseDown += delegate { box.Focus(); };
            frame.Paint += (sender, e) =>
            {
                using (var p = new Pen(box.Focused ? Accent : UiTheme.Line))
                    e.Graphics.DrawRectangle(p, 0, 0, frame.Width - 1, frame.Height - 1);
            };
            box.Enter += delegate { frame.BackColor = UiTheme.Selected; frame.Invalidate(); };
            box.Leave += delegate { frame.BackColor = UiTheme.Surface; frame.Invalidate(); };
            table.Controls.Add(frame, column + 1, row);

            Button clear = new Button();
            clear.Text = "×";
            clear.AccessibleName = "清除" + text;
            clear.Size = new Size(24, 24);
            clear.Anchor = AnchorStyles.Left;
            clear.Margin = new Padding(4, 9, 0, 9);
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
            table.Controls.Add(clear, column + 2, row);
        }

        private void AddDirRow(TableLayoutPanel table, int row)
        {
            Label label = new Label();
            label.Text = "保存目录";
            label.AutoSize = true;
            label.Anchor = AnchorStyles.Left;
            label.Margin = new Padding(0, 8, 10, 0);
            table.Controls.Add(label, 0, row);

            _dirBox.Width = 325;
            _dirBox.BorderStyle = BorderStyle.FixedSingle;
            _dirBox.Margin = new Padding(0, 4, 6, 4);
            _dirBox.Text = AppSettings.Current.SaveDir;

            Button browse = new ActionButton();
            browse.Text = "浏览…";
            browse.Size = new Size(75, 30);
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
            box.Enter += delegate
            {
                box.Tag = box.Text;
                box.BackColor = UiTheme.Selected;
                _feedback.Text = "正在录制按键    ·    Backspace 清空";
            };
            box.Leave += delegate
            {
                box.BackColor = UiTheme.Surface;
                _feedback.Text = "Ctrl + S   保存     ·     Esc   取消";
                if (box.Text.Length > 0 && HotkeyDef.Parse(box.Text).Key == Keys.None)
                    box.Text = (string)box.Tag;
            };
        }

        internal bool TryRecordHotkey(int key, uint modifiers)
        {
            if (!(ActiveControl is TextBox box) || !box.ReadOnly || !box.Focused || key == 0) return false;
            box.Text = HotkeyDef.Format((Keys)key, modifiers);
            box.Tag = box.Text;
            return true;
        }

        private void HotkeyBoxKeyDown(object sender, KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;

            TextBox box = (TextBox)sender;
            uint mods = ModifiersOf(e.Modifiers);
            if (HotkeyDef.WinPressed()) mods |= NativeMethods.MOD_WIN;
            Keys key = e.KeyCode;

            if (key == Keys.Back)
            {
                box.Text = "";
                box.Tag = "";
                return;
            }

            if (key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu ||
                key == Keys.LWin || key == Keys.RWin)
            {
                box.Text = PrefixOf(mods);
                return;
            }

            box.Text = HotkeyDef.Format(key, mods);
            box.Tag = box.Text;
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
            if ((mods & NativeMethods.MOD_WIN) != 0) s += "Win+";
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

            var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < texts.Length; i++)
            {
                if (texts[i].Length == 0) continue;

                HotkeyDef def = HotkeyDef.Parse(texts[i]);
                if (def.Key == Keys.None)
                {
                    SetPage(1);
                    MessageBox.Show(this, names[i] + "热键无效，请重新录制，或点 × 清空。", "SnapPin",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                string signature = HotkeyDef.Format(def.Key, def.Mods);
                string previous;
                if (seen.TryGetValue(signature, out previous))
                {
                    SetPage(1);
                    MessageBox.Show(this, previous + "和" + names[i] + "都使用了 " + signature + "，请更换其中一项。", "SnapPin",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                seen.Add(signature, names[i]);
            }

            AppSettings cfg = AppSettings.Current.Copy();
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
            if (!cfg.Save())
            {
                MessageBox.Show(this, "保存失败，请检查配置文件夹的写入权限后重试。", "SnapPin",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            AppSettings.Current = cfg;
            cfg.ApplyAutoStart();

            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                _section?.Dispose();
                _keyFont.Dispose();
                _tabFont?.Dispose();
                _activeTabFont?.Dispose();
            }
        }
    }
}
