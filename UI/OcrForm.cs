using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace SnapPin
{
    internal sealed class OcrForm : Form
    {
        private readonly Bitmap _source;
        private readonly TextBox _result = new TextBox();
        private readonly Label _status = new Label();
        private readonly OptionPicker _lang = new OptionPicker("识别语言");
        private readonly ActionButton _copy = new ActionButton { Text = "复制全文", Primary = true };
        private readonly ActionButton _retry = new ActionButton { Text = "重新识别" };
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private readonly List<OcrWord> _initial;
        internal List<OcrWord> Words { get; private set; }

        public OcrForm(Bitmap source, List<OcrWord> initial)
        {
            _source = source;
            _initial = initial;
            Text = "SnapPin   ·   文字识别";
            Font = new Font("Microsoft YaHei UI", 9f);
            BackColor = Color.White;
            ForeColor = UiTheme.Ink;
            TopMost = true;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(520, 368);
            MinimumSize = new Size(490, 280);
            KeyPreview = true;
            var title = new Label { Text = "识别结果", Font = new Font(Font.FontFamily, 13f, FontStyle.Bold) };
            title.SetBounds(18, 19, 134, 34);
            _lang.Items.AddRange(new object[] { "中英混合 / 系统", "英语", "日语", "韩语" });
            _lang.SelectedIndex = 0;
            _lang.SetBounds(244, 18, 144, 28);
            _lang.Anchor = _copy.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _copy.SetBounds(400, 14, 100, 34);
            _result.Multiline = true;
            _result.MaxLength = 0;
            _result.AcceptsReturn = true;
            _result.ScrollBars = ScrollBars.Vertical;
            _result.Font = new Font(Font.FontFamily, 11f);
            _result.BackColor = UiTheme.Surface;
            _result.ForeColor = UiTheme.Ink;
            _result.BorderStyle = BorderStyle.None;
            _result.Dock = DockStyle.Fill;
            _result.AccessibleName = "可编辑识别结果";
            var box = new Panel { BackColor = UiTheme.Surface, Padding = new Padding(14) };
            box.SetBounds(20, 64, 480, 238);
            box.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom;
            box.Controls.Add(_result);
            _retry.SetBounds(400, 317, 100, 33);
            _retry.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            _status.SetBounds(18, 316, 370, 34);
            _status.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            _status.ForeColor = UiTheme.Muted;
            _status.TextAlign = ContentAlignment.MiddleLeft;
            _status.AutoEllipsis = true;
            Controls.AddRange(new Control[] { title, _lang, _copy, box, _status, _retry });
            _copy.Click += delegate
            {
                try { Clipboard.SetText(_result.Text); _status.Text = "已复制到剪贴板"; }
                catch (Exception ex) { _status.Text = ex.Message; }
            };
            _result.TextChanged += delegate { _copy.Enabled = _result.TextLength > 0; };
            Shown += delegate { if (_initial != null && _initial.Count > 0) Display(_initial); else Scan(); };
            _retry.Click += delegate { Scan(); };
            _lang.SelectionChangeCommitted += delegate { Scan(); };
            KeyDown += (s,e) => { if (e.KeyCode == Keys.Escape && !_lang.DroppedDown) Close(); };
        }

        internal static List<OcrWord> Open(Form owner, Bitmap source, List<OcrWord> initial = null)
        {
            using (var f = new OcrForm(source, initial))
            {
                f.ShowDialog(owner);
                return f.Words;
            }
        }

        private async void Scan()
        {
            if (!_retry.Enabled) return;
            if (_result.Modified && MessageBox.Show(this, "重新识别会替换已修改的文字，继续吗？", Text,
                MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            _retry.Enabled = _lang.Enabled = _copy.Enabled = false;
            _result.ReadOnly = true;
            _status.Text = "正在本机识别…";
            try
            {
                string language = new[] { "zh-Hans-CN", "en", "ja", "ko" }[_lang.SelectedIndex];
                var words = await LocalOcr.ReadAsync((Bitmap)_source.Clone(), language, _stop.Token);
                if (!IsDisposed) Display(words);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!IsDisposed) _status.Text = "识别失败 · " + ex.Message; }
            finally
            {
                if (!IsDisposed)
                {
                    _result.ReadOnly = false;
                    _retry.Enabled = _lang.Enabled = true;
                    _copy.Enabled = _result.TextLength > 0;
                }
            }
        }

        internal void Display(List<OcrWord> words)
        {
            Words = words;
            _result.Text = Join(words, 0, words.Count - 1);
            _result.Modified = false;
            _status.Text = words.Count == 0 ? "未找到文字，可更换识别语言后重试" : "本地识别  ·  可直接校对，选中文字按 Ctrl+C 复制";
            _result.Focus();
            _result.Select(0, 0);
        }

        internal static string Join(List<OcrWord> words, int first, int last)
        {
            var text = new StringBuilder();
            for (int i = first; i <= last; i++)
            {
                var w = words[i];
                if (i > first)
                {
                    if (words[i-1].Line != w.Line) text.AppendLine();
                    else if (text.Length > 0 && w.Text.Length > 0 && text[text.Length-1] < 256 &&
                        w.Text[0] < 256 && !char.IsPunctuation(w.Text[0])) text.Append(' ');
                }
                text.Append(w.Text);
            }
            return text.ToString();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_stop.IsCancellationRequested) { _stop.Cancel(); _stop.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
