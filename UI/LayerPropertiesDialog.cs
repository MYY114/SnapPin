using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace SnapPin
{
    // 属性编辑只操作值，不持有画布或图层位图。点击应用才提交一次历史记录。
    internal sealed class LayerProperties
    {
        public string Name;
        public Size Size;
        public float Angle;
        public int Alpha;
        public Color Ink;
        public string Text, Family;
        public float FontSize;
        public bool Bold, Italic, Fill, Outline;
        public bool HasText => Text != null;
    }

    internal sealed class LayerPropertiesDialog : Form
    {
        private readonly LayerProperties _draft;
        private readonly TextBox _name = new TextBox();
        private readonly OpacitySlider _opacity = new OpacitySlider();
        private readonly NumericUpDown _angle;
        private NumericUpDown _width, _height, _size;
        private TextBox _hex, _text;
        private ComboBox _family;
        private CheckBox _bold, _italic, _fill, _outline;
        private Button _swatch;
        private Label _preview;
        private Font _previewFont;

        public LayerPropertiesDialog(LayerProperties draft)
        {
            _draft = draft;
            Text = "图层属性";
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = false;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Microsoft YaHei UI", 9f);
            BackColor = Color.White;
            ForeColor = UiTheme.Ink;
            ClientSize = new Size(468, draft.HasText ? 494 : 267);

            Caption("图层名称", 20, 16);
            _name.Text = draft.Name;
            Place(_name, 20, 40, 278, 26, "图层名称");
            Caption("旋转角度 (°)", 318, 16);
            _angle = Number(318, 40, 130, -360, 360, (decimal)draft.Angle % 360m, "旋转角度");
            _angle.DecimalPlaces = 1;

            if (draft.HasText) BuildText();
            else
            {
                Caption("宽度 (px)", 20, 82);
                Caption("高度 (px)", 166, 82);
                _width = Number(20, 106, 130, 1, Math.Max(32768, draft.Size.Width), draft.Size.Width, "宽度");
                _height = Number(166, 106, 132, 1, Math.Max(32768, draft.Size.Height), draft.Size.Height, "高度");
            }

            int y = draft.HasText ? 279 : 82;
            if (!draft.Ink.IsEmpty)
            {
                Caption("颜色", 318, y);
                _swatch = new Button { FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, UseVisualStyleBackColor = false };
                _swatch.FlatAppearance.BorderColor = UiTheme.Line;
                Place(_swatch, 318, y + 23, 35, 26, "选择颜色");
                _hex = new TextBox { MaxLength = 7, CharacterCasing = CharacterCasing.Upper };
                Place(_hex, 359, y + 24, 89, 26, "十六进制颜色");
                _hex.TextChanged += delegate
                {
                    if (TryInk(out var color))
                    {
                        _swatch.BackColor = color;
                        _hex.ForeColor = UiTheme.Ink;
                        RefreshPreview();
                    }
                    else _hex.ForeColor = UiTheme.Danger;
                };
                _hex.Text = Hex(draft.Ink);
                _swatch.Click += delegate
                {
                    using (var picker = new ColorDialog { FullOpen = true, Color = _swatch.BackColor })
                        if (picker.ShowDialog(this) == DialogResult.OK) _hex.Text = Hex(picker.Color);
                };
            }

            _opacity.Alpha = draft.Alpha;
            Place(_opacity, 20, y + 65, 428, 30, "图层不透明度");
            _opacity.Changed += delegate { RefreshPreview(); };
            if (draft.HasText)
            {
                _preview = new Label { TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 8, 0),
                    AutoEllipsis = true, UseMnemonic = false };
                Place(_preview, 20, 384, 428, 42, "文字预览");
                RefreshPreview();
            }

            var cancel = new ActionButton { Text = "取消", DialogResult = DialogResult.Cancel };
            var ok = new ActionButton { Text = "应用", Primary = true };
            Place(cancel, 256, ClientSize.Height - 52, 88, 34, "取消");
            Place(ok, 354, ClientSize.Height - 52, 94, 34, "应用");
            ok.Click += delegate { Apply(); };
            CancelButton = cancel;
            AcceptButton = ok;
            Shown += delegate
            {
                var field = _text ?? _name;
                field.Focus();
                field.SelectAll();
            };
        }

        private void Place(Control c, int x, int y, int w, int h, string title)
        {
            c.SetBounds(x, y, w, h);
            c.AccessibleName = title;
            Controls.Add(c);
        }

        private void Caption(string caption, int x, int y)
        {
            Place(new Label { Text = caption, ForeColor = UiTheme.Muted }, x, y, 125, 22, caption);
        }

        private NumericUpDown Number(int x, int y, int w, decimal min, decimal max, decimal value, string caption)
        {
            var c = new NumericUpDown { Maximum = max, Minimum = min, Value = Math.Max(min, Math.Min(max, value)) };
            Place(c, x, y, w, 26, caption);
            return c;
        }

        private CheckBox Option(string caption, int x, bool value)
        {
            var check = new CheckBox { Text = caption, Checked = value };
            Place(check, x, 301, 72, 26, caption);
            check.CheckedChanged += delegate
            {
                _outline.Enabled = !_fill.Checked;
                RefreshPreview();
            };
            return check;
        }

        private void BuildText()
        {
            Caption("文字内容", 20, 82);
            _text = new TextBox { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical,
                ImeMode = ImeMode.On, Text = _draft.Text };
            Place(_text, 20, 106, 428, 90, "文字内容");
            Caption("字体", 20, 210);
            _family = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, MaxDropDownItems = 12 };
            foreach (FontFamily ff in FontFamily.Families)
                using (ff) _family.Items.Add(ff.Name);
            if (!_family.Items.Contains(_draft.Family)) _family.Items.Add(_draft.Family);
            Place(_family, 20, 234, 278, 26, "字体");
            _family.SelectedIndex = _family.Items.IndexOf(_draft.Family);
            Caption("字号", 318, 210);
            _size = Number(318, 234, 130, 8, 96, (decimal)_draft.FontSize, "字号");
            _size.DecimalPlaces = 1;
            Caption("文字样式", 20, 279);
            _bold = Option("粗体", 20, _draft.Bold);
            _italic = Option("斜体", 92, _draft.Italic);
            _fill = Option("底色", 164, _draft.Fill);
            _outline = Option("描边", 236, _draft.Outline);
            _outline.Enabled = !_fill.Checked;
            _text.TextChanged += delegate { RefreshPreview(); };
            _family.SelectedIndexChanged += delegate { RefreshPreview(); };
            _size.ValueChanged += delegate { RefreshPreview(); };
        }

        private static string Hex(Color c) => "#" + (c.ToArgb() & 0xffffff).ToString("X6", CultureInfo.InvariantCulture);

        private bool TryInk(out Color color)
        {
            color = Color.Empty;
            if (_hex == null) return true;
            string s = _hex.Text.Trim();
            if (s.StartsWith("#", StringComparison.Ordinal)) s = s.Substring(1);
            if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
                return false;
            color = Color.FromArgb(rgb | unchecked((int)0xff000000));
            return true;
        }

        private void Apply()
        {
            if (_name.Text.Trim().Length == 0) { _name.Focus(); return; }
            if (!TryInk(out var color))
            {
                MessageBox.Show(this, "请输入 6 位十六进制颜色，例如 #2563EB。", Text);
                _hex.Focus();
                return;
            }
            if (_draft.HasText)
            {
                if (_text.TextLength == 0) { _text.Focus(); return; }
                _draft.Text = _text.Text;
                _draft.Family = _family.Text;
                _draft.FontSize = (float)_size.Value;
                _draft.Bold = _bold.Checked;
                _draft.Italic = _italic.Checked;
                _draft.Fill = _fill.Checked;
                _draft.Outline = _outline.Checked;
            }
            else _draft.Size = new Size((int)_width.Value, (int)_height.Value);
            _draft.Name = _name.Text.Trim();
            _draft.Ink = color;
            _draft.Alpha = _opacity.Alpha;
            if (_angle.Value != (decimal)_draft.Angle % 360m) _draft.Angle = (float)_angle.Value;
            DialogResult = DialogResult.OK;
        }

        private void RefreshPreview()
        {
            if (_preview == null) return;
            FontStyle style = (_bold.Checked ? FontStyle.Bold : FontStyle.Regular) |
                              (_italic.Checked ? FontStyle.Italic : FontStyle.Regular);
            float size = Math.Min(23, (float)_size.Value);
            if (_previewFont == null || _previewFont.Name != _family.Text ||
                Math.Abs(_previewFont.Size - size) > 0.01f || _previewFont.Style != style)
            {
                Font old = _previewFont;
                try { _previewFont = new Font(_family.Text, size, style); }
                catch (ArgumentException) { _previewFont = new Font(Font, style); }
                _preview.Font = _previewFont;
                old?.Dispose();
            }
            var ink = _swatch.BackColor;
            var contrast = ink.GetBrightness() > 0.55f ? Color.Black : Color.White;
            _preview.Text = _text.TextLength > 0 ? _text.Text : "文字预览";
            _preview.BackColor = _fill.Checked ? Blend(ink) : UiTheme.Surface;
            _preview.ForeColor = Blend(_fill.Checked ? contrast : ink);
        }

        private Color Blend(Color ink)
        {
            var c = UiTheme.Surface;
            int a = _opacity.Alpha;
            return Color.FromArgb((ink.R * a + c.R * (255 - a)) / 255, (ink.G * a + c.G * (255 - a)) / 255,
                (ink.B * a + c.B * (255 - a)) / 255);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _previewFont?.Dispose();
            base.Dispose(disposing);
        }
    }
}
