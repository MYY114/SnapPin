using System;
using System.Drawing;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>轻量单行输入框。替代 Interaction.InputBox，避免无 owner 的模态框在置顶遮罩上卡住。</summary>
    internal sealed class TextPromptDialog : Form
    {
        private readonly TextBox _box;

        public string RawValue => _box.Text;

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
}
