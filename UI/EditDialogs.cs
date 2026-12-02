using System;
using System.Drawing;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>轻量单行输入框。替代 Interaction.InputBox，避免无 owner 的模态框在置顶遮罩上卡住。</summary>
    internal sealed class TextPromptDialog : Form
    {
        private readonly TextBox _box;

        public string Value
        {
            get { return _box.Text.Trim(); }
        }

        public TextPromptDialog(string title, string prompt, string initialValue)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            TopMost = true;
            Font = new Font("Microsoft YaHei UI", 9f);
            BackColor = Color.White;
            ClientSize = new Size(380, 138);

            Label label = new Label();
            label.Text = prompt;
            label.AutoSize = false;
            label.SetBounds(16, 16, 348, 22);
            label.ForeColor = Color.FromArgb(55, 58, 64);
            label.Font = new Font("Microsoft YaHei UI", 9f);
            Controls.Add(label);

            _box = new TextBox();
            _box.SetBounds(16, 42, 348, 26);
            _box.Text = initialValue ?? "";
            _box.Font = new Font("Microsoft YaHei UI", 10f);
            _box.ImeMode = ImeMode.On;
            Controls.Add(_box);

            Button ok = new Button();
            ok.Text = "确定";
            ok.SetBounds(216, 90, 72, 28);
            ok.FlatStyle = FlatStyle.Flat;
            ok.FlatAppearance.BorderColor = Color.FromArgb(30, 136, 229);
            ok.BackColor = Color.FromArgb(30, 136, 229);
            ok.ForeColor = Color.White;
            ok.DialogResult = DialogResult.OK;
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.SetBounds(296, 90, 72, 28);
            cancel.FlatStyle = FlatStyle.Flat;
            cancel.FlatAppearance.BorderColor = Color.FromArgb(210, 214, 220);
            cancel.BackColor = Color.White;
            cancel.ForeColor = Color.FromArgb(55, 58, 64);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
            Shown += delegate
            {
                _box.Focus();
                _box.SelectAll();
            };
        }
    }

    /// <summary>文字图层的内容与样式编辑框。</summary>
    internal sealed class TextLayerDialog : Form
    {
        private readonly TextBox _text;
        private readonly ComboBox _fontBox;
        private readonly NumericUpDown _sizeBox;
        private readonly CheckBox _boldBox;
        private readonly CheckBox _italicBox;
        private readonly CheckBox _fillBox;
        private readonly CheckBox _outlineBox;
        private readonly Button _colorButton;
        private readonly Label _preview;
        private Font _previewFont;
        private Color _ink;

        public string TextValue { get { return _text.Text; } }
        public string FontFamilyName { get { return _fontBox.Text; } }
        public float FontSizeValue { get { return (float)_sizeBox.Value; } }
        public bool BoldValue { get { return _boldBox.Checked; } }
        public bool ItalicValue { get { return _italicBox.Checked; } }
        public bool FillValue { get { return _fillBox.Checked; } }
        public bool OutlineValue { get { return _outlineBox.Checked; } }
        public Color InkValue { get { return _ink; } }

        public TextLayerDialog(string text, string family, float size,
            bool bold, bool italic, bool fill, bool outline, Color ink)
        {
            Text = "编辑文字";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            TopMost = true;
            Font = new Font("Microsoft YaHei UI", 9f);
            BackColor = Color.White;
            ClientSize = new Size(460, 356);

            Label textLabel = MakeLabel("文字内容", 16, 14, 200);
            Controls.Add(textLabel);

            _text = new TextBox();
            _text.SetBounds(16, 36, 428, 88);
            _text.Multiline = true;
            _text.AcceptsReturn = true;
            _text.ScrollBars = ScrollBars.Vertical;
            _text.Font = new Font("Microsoft YaHei UI", 10f);
            _text.Text = text ?? "";
            _text.ImeMode = ImeMode.On;
            _text.TextChanged += delegate { UpdatePreview(); };
            Controls.Add(_text);

            Controls.Add(MakeLabel("字体", 16, 140, 70));
            _fontBox = new ComboBox();
            _fontBox.SetBounds(16, 162, 242, 26);
            _fontBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _fontBox.MaxDropDownItems = 12;
            _fontBox.Font = new Font("Microsoft YaHei UI", 9f);
            foreach (FontFamily ff in FontFamily.Families)
            {
                try { _fontBox.Items.Add(ff.Name); }
                catch { }
            }
            SelectFont(family);
            _fontBox.SelectedIndexChanged += delegate { UpdatePreview(); };
            Controls.Add(_fontBox);

            Controls.Add(MakeLabel("字号", 272, 140, 50));
            _sizeBox = new NumericUpDown();
            _sizeBox.SetBounds(272, 162, 64, 26);
            _sizeBox.Minimum = 8;
            _sizeBox.Maximum = 96;
            _sizeBox.DecimalPlaces = 0;
            _sizeBox.Value = Math.Max(8, Math.Min(96, (decimal)size));
            _sizeBox.ValueChanged += delegate { UpdatePreview(); };
            Controls.Add(_sizeBox);

            _boldBox = new CheckBox();
            _boldBox.Text = "粗体";
            _boldBox.SetBounds(348, 162, 52, 24);
            _boldBox.Checked = bold;
            _boldBox.CheckedChanged += delegate { UpdatePreview(); };
            Controls.Add(_boldBox);

            _italicBox = new CheckBox();
            _italicBox.Text = "斜体";
            _italicBox.SetBounds(402, 162, 52, 24);
            _italicBox.Checked = italic;
            _italicBox.CheckedChanged += delegate { UpdatePreview(); };
            Controls.Add(_italicBox);

            Controls.Add(MakeLabel("颜色", 16, 204, 50));
            _colorButton = new Button();
            _colorButton.SetBounds(60, 199, 90, 28);
            _colorButton.FlatStyle = FlatStyle.Flat;
            _colorButton.FlatAppearance.BorderColor = Color.FromArgb(200, 204, 210);
            _colorButton.Font = new Font("Microsoft YaHei UI", 9f);
            _colorButton.Click += delegate { PickColor(); };
            Controls.Add(_colorButton);

            _fillBox = new CheckBox();
            _fillBox.Text = "文字底色";
            _fillBox.SetBounds(172, 202, 92, 24);
            _fillBox.Checked = fill;
            _fillBox.CheckedChanged += delegate
            {
                _outlineBox.Enabled = !_fillBox.Checked;
                UpdatePreview();
            };
            Controls.Add(_fillBox);

            _outlineBox = new CheckBox();
            _outlineBox.Text = "描边";
            _outlineBox.SetBounds(270, 202, 66, 24);
            _outlineBox.Checked = outline;
            _outlineBox.Enabled = !fill;
            _outlineBox.CheckedChanged += delegate { UpdatePreview(); };
            Controls.Add(_outlineBox);

            _preview = new Label();
            _preview.SetBounds(16, 238, 428, 52);
            _preview.AutoSize = false;
            _preview.TextAlign = ContentAlignment.MiddleLeft;
            _preview.Padding = new Padding(8, 0, 8, 0);
            _preview.BorderStyle = BorderStyle.FixedSingle;
            Controls.Add(_preview);

            Button ok = new Button();
            ok.Text = "应用";
            ok.SetBounds(296, 310, 72, 28);
            ok.FlatStyle = FlatStyle.Flat;
            ok.FlatAppearance.BorderColor = Color.FromArgb(30, 136, 229);
            ok.BackColor = Color.FromArgb(30, 136, 229);
            ok.ForeColor = Color.White;
            ok.Click += delegate
            {
                if (string.IsNullOrEmpty(_text.Text))
                {
                    MessageBox.Show(this, "文字内容不能为空。", "编辑文字",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    _text.Focus();
                    return;
                }
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.SetBounds(376, 310, 68, 28);
            cancel.FlatStyle = FlatStyle.Flat;
            cancel.FlatAppearance.BorderColor = Color.FromArgb(210, 214, 220);
            cancel.BackColor = Color.White;
            cancel.ForeColor = Color.FromArgb(55, 58, 64);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            CancelButton = cancel;
            _ink = ink.IsEmpty ? Color.FromArgb(0xE5, 0x39, 0x35) : ink;
            UpdateColorButton();
            UpdatePreview();
            Shown += delegate
            {
                _text.Focus();
                _text.SelectAll();
            };
        }

        private static Label MakeLabel(string text, int x, int y, int width)
        {
            Label label = new Label();
            label.Text = text;
            label.SetBounds(x, y, width, 20);
            label.ForeColor = Color.FromArgb(70, 74, 80);
            label.Font = new Font("Microsoft YaHei UI", 9f);
            return label;
        }

        private void SelectFont(string family)
        {
            string wanted = string.IsNullOrEmpty(family) ? "Microsoft YaHei UI" : family;
            int index = _fontBox.FindStringExact(wanted);
            if (index < 0)
            {
                _fontBox.Items.Add(wanted);
                index = _fontBox.FindStringExact(wanted);
            }
            if (index >= 0) _fontBox.SelectedIndex = index;
            else if (_fontBox.Items.Count > 0) _fontBox.SelectedIndex = 0;
        }

        private void PickColor()
        {
            using (ColorDialog dlg = new ColorDialog())
            {
                dlg.Color = _ink;
                dlg.FullOpen = true;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _ink = dlg.Color;
                    UpdateColorButton();
                    UpdatePreview();
                }
            }
        }

        private void UpdateColorButton()
        {
            _colorButton.BackColor = _ink;
            double lum = (_ink.R * 0.299 + _ink.G * 0.587 + _ink.B * 0.114) / 255.0;
            _colorButton.ForeColor = lum > 0.55 ? Color.Black : Color.White;
            _colorButton.Text = "颜色…";
        }

        private void UpdatePreview()
        {
            if (_preview == null) return;
            FontStyle style = FontStyle.Regular;
            if (_boldBox.Checked) style |= FontStyle.Bold;
            if (_italicBox.Checked) style |= FontStyle.Italic;
            Font oldFont = _previewFont;
            try
            {
                float previewSize = Math.Max(9f, Math.Min(26f, (float)_sizeBox.Value));
                _previewFont = new Font(_fontBox.Text, previewSize, style, GraphicsUnit.Point);
            }
            catch
            {
                _previewFont = new Font("Microsoft YaHei UI", 12f, style, GraphicsUnit.Point);
            }
            _preview.Font = _previewFont;
            if (oldFont != null) oldFont.Dispose();

            _preview.Text = string.IsNullOrEmpty(_text.Text) ? "文字预览" : _text.Text;
            if (_fillBox.Checked)
            {
                _preview.BackColor = Color.FromArgb(225, _ink);
                double lum = (_ink.R * 0.299 + _ink.G * 0.587 + _ink.B * 0.114) / 255.0;
                _preview.ForeColor = lum > 0.55 ? Color.Black : Color.White;
            }
            else
            {
                _preview.BackColor = Color.White;
                _preview.ForeColor = _ink;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _previewFont != null)
            {
                _previewFont.Dispose();
                _previewFont = null;
            }
            base.Dispose(disposing);
        }
    }
}
