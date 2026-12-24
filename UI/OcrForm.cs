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
        private CancellationTokenSource _scan;
        private readonly bool _hasModel = LocalOcr.HasModel;
        private int _previous;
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
            if (_hasModel) _lang.Items.Add("高精度 · 中英混合");
            _lang.Items.AddRange(new object[] { "系统 · 中英混合", "系统 · 英语", "系统 · 日语", "系统 · 韩语" });
            _lang.SelectedIndex = 0;
            _lang.SetBounds(210, 18, 178, 28);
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
            _retry.Click += delegate
            {
                if (_scan == null) Scan();
                else
                {
                    _retry.Enabled = false;
                    _status.Text = "正在停止…";
                    _scan.Cancel();
                }
            };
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
            if (_scan != null) return;
            if (_result.Modified && MessageBox.Show(this, "重新识别会替换已修改的文字，继续吗？", Text,
                MessageBoxButtons.OKCancel) != DialogResult.OK)
            {
                _lang.SelectedIndex = _previous;
                return;
            }
            var stop = _scan = new CancellationTokenSource();
            _lang.Enabled = _copy.Enabled = false;
            _retry.Text = "停止识别";
            _result.ReadOnly = true;
            int index = _lang.SelectedIndex - (_hasModel ? 1 : 0);
            _status.Text = index < 0 ? "正在本机进行高精度识别…" : "正在使用 Windows 识别…";
            try
            {
                string language = index < 0 ? "zh-Hans-CN" : new[] { "system", "en", "ja", "ko" }[index];
                var words = await LocalOcr.ReadAsync((Bitmap)_source.Clone(), language, stop.Token);
                stop.Token.ThrowIfCancellationRequested();
                if (!IsDisposed) Display(words);
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed) _status.Text = "已停止识别";
            }
            catch (Exception ex) { if (!IsDisposed) _status.Text = "识别失败 · " + ex.Message; }
            finally
            {
                _scan = null;
                stop.Dispose();
                if (!IsDisposed)
                {
                    _lang.SelectedIndex = _previous;
                    _retry.Text = "重新识别";
                    _result.ReadOnly = false;
                    _retry.Enabled = _lang.Enabled = true;
                    _copy.Enabled = _result.TextLength > 0;
                }
            }
        }

        internal void Display(List<OcrWord> words)
        {
            Words = words;
            var info = words as OcrResult;
            if (info != null)
            {
                if (info.Neural && _hasModel) _lang.SelectedIndex = 0;
                else if (info.Fallback) _lang.SelectedIndex = _hasModel ? 1 : 0;
                else if (_initial == words && !info.Neural)
                {
                    var code = info.Engine.Split('-')[0];
                    _lang.SelectedIndex = (_hasModel ? 1 : 0) +
                        (code == "en" ? 1 : code == "ja" ? 2 : code == "ko" ? 3 : 0);
                }
            }
            _previous = _lang.SelectedIndex;
            _result.Text = Join(words, 0, words.Count - 1);
            _result.Modified = false;
            _status.Text = info?.Fallback == true ? "高精度引擎不可用，已改用 Windows 识别" :
                words.Count == 0 ? "未找到文字，可切换引擎或语言重试" : "本地识别  ·  可直接校对，选中文字按 Ctrl+C 复制";
            _result.Focus();
            _result.Select(0, 0);
        }

        internal static string Join(List<OcrWord> words, int first, int last)
        {
            bool literal = words is OcrResult result && result.Neural;
            var text = new StringBuilder();
            for (int i = first; i <= last; i++)
            {
                var w = words[i];
                if (i > first)
                {
                    if (words[i-1].Line != w.Line) text.AppendLine();
                    else if (!literal && text.Length > 0 && w.Text.Length > 0 && text[text.Length-1] < 256 &&
                        w.Text[0] < 256 && !char.IsPunctuation(w.Text[0])) text.Append(' ');
                }
                text.Append(w.Text);
            }
            return text.ToString();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _scan?.Cancel();
            base.Dispose(disposing);
        }
    }
}
