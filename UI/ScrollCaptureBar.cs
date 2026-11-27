using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>长截图的抓帧/拼接控制条。支持自动滚轮抓取和手动滚动两种模式。</summary>
    internal sealed class ScrollCaptureBar : Form
    {
        private static readonly Color Accent = Color.FromArgb(30, 136, 229);

        private readonly Rectangle _rect;
        private readonly Label _status = new Label();
        private readonly Label _hint = new Label();
        private readonly Button _autoBtn = new Button();
        private readonly Button _manualBtn = new Button();
        private readonly Button _doneBtn = new Button();
        private readonly Button _cancelBtn = new Button();

        private Bitmap _acc;
        private bool _running;
        private int _frames;
        private int _noNew;
        private readonly System.Windows.Forms.Timer _manualTimer = new System.Windows.Forms.Timer();
        private readonly object _sync = new object();
        private bool _closed;

        public ScrollCaptureBar(Rectangle screenRect)
        {
            _rect = screenRect;

            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            TopMost = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "SnapPin 长截图";
            BackColor = Color.FromArgb(32, 34, 38);
            ForeColor = Color.White;
            Font = new Font("Microsoft YaHei", 9f);
            ClientSize = new Size(430, 116);

            Point anchor = new Point(screenRect.Right - 430, screenRect.Bottom + 8);
            Rectangle wa = Screen.FromRectangle(screenRect).WorkingArea;
            if (anchor.Y + Height > wa.Bottom) anchor.Y = screenRect.Top - Height - 8;
            if (anchor.X < wa.Left) anchor.X = wa.Left;
            if (anchor.Y < wa.Top) anchor.Y = wa.Top;
            Location = anchor;

            BuildUi();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            _autoBtn.Focus();
        }

        private void BuildUi()
        {
            _status.SetBounds(14, 10, 402, 20);
            _status.Text = "选区 " + _rect.Width + " × " + _rect.Height + " · 准备就绪";
            _status.ForeColor = Color.FromArgb(200, 200, 200);

            _hint.SetBounds(14, 32, 402, 20);
            _hint.Text = "自动模式：光标停在被截窗口内，程序会自己滚轮并拼接";
            _hint.ForeColor = Color.FromArgb(150, 150, 150);

            _autoBtn.SetBounds(14, 66, 100, 34);
            _autoBtn.Text = "自动滚动";
            StyleAccent(_autoBtn);
            _autoBtn.Click += delegate { StartAuto(); };

            _manualBtn.SetBounds(122, 66, 100, 34);
            _manualBtn.Text = "手动滚动";
            _manualBtn.FlatStyle = FlatStyle.Flat;
            _manualBtn.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 96);
            _manualBtn.ForeColor = Color.White;
            _manualBtn.Click += delegate { StartManual(); };

            _doneBtn.SetBounds(230, 66, 90, 34);
            _doneBtn.Text = "完成";
            _doneBtn.Enabled = false;
            _doneBtn.FlatStyle = FlatStyle.Flat;
            _doneBtn.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 96);
            _doneBtn.ForeColor = Color.White;
            _doneBtn.Click += delegate { Finish(); };

            _cancelBtn.SetBounds(328, 66, 88, 34);
            _cancelBtn.Text = "取消";
            _cancelBtn.FlatStyle = FlatStyle.Flat;
            _cancelBtn.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 96);
            _cancelBtn.ForeColor = Color.FromArgb(220, 220, 220);
            _cancelBtn.Click += delegate
            {
                _running = false;
                Close();
            };

            Controls.Add(_status);
            Controls.Add(_hint);
            Controls.Add(_autoBtn);
            Controls.Add(_manualBtn);
            Controls.Add(_doneBtn);
            Controls.Add(_cancelBtn);

            _manualTimer.Interval = 800;
            _manualTimer.Tick += delegate { CaptureOnce(); };

            AcceptButton = _autoBtn;
            CancelButton = _cancelBtn;
        }

        private static void StyleAccent(Button b)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = Accent;
            b.ForeColor = Color.White;
        }

        // ───────── 自动模式 ─────────

        private void StartAuto()
        {
            if (_running) return;
            _running = true;
            _autoBtn.Enabled = false;
            _manualBtn.Enabled = false;
            _doneBtn.Enabled = true;
            _hint.Text = "光标请停在被截窗口内，自动滚动中…（Esc 可取消）";

            Task.Run((Action)AutoLoop);
        }

        private void AutoLoop()
        {
            try
            {
                // 把焦点交给目标窗口：光标移到选区中心，并把根窗口拉到前台
                Point center = new Point(_rect.Left + _rect.Width / 2, _rect.Top + _rect.Height / 2);
                NativeMethods.SetCursorPos(center.X, center.Y);
                NativeMethods.POINT pt;
                pt.X = center.X;
                pt.Y = center.Y;
                IntPtr hwnd = NativeMethods.GetAncestor(NativeMethods.WindowFromPoint(pt), NativeMethods.GA_ROOT);
                if (hwnd != IntPtr.Zero) NativeMethods.SetForegroundWindow(hwnd);
                Thread.Sleep(220);

                Bitmap first = ScreenCapture.Capture(_rect);
                lock (_sync) _acc = first;
                _frames = 1;
                ReportStatus();

                for (int i = 0; i < 400 && _running; i++)
                {
                    NativeMethods.POINT cpt;
                    cpt.X = center.X;
                    cpt.Y = center.Y;
                    IntPtr child = NativeMethods.WindowFromPoint(cpt);
                    bool posted = NativeMethods.PostWheel(child, center.X, center.Y, -360);
                    if (!posted) NativeMethods.ScrollWheel(-360);
                    Thread.Sleep(420);

                    Bitmap frame = ScreenCapture.Capture(_rect);
                    StitchEngine.MatchResult match;
                    Bitmap current;
                    lock (_sync) current = _acc;

                    match = StitchEngine.Analyze(current, frame);
                    if (match.SameAsPrevious || !match.HasNewContent)
                    {
                        frame.Dispose();
                        _noNew++;
                        if (_noNew >= 3) break;
                        continue;
                    }

                    _noNew = 0;
                    Bitmap merged = StitchEngine.Append(current, frame, match.Overlap);
                    frame.Dispose();

                    lock (_sync)
                    {
                        if (_acc != null && !ReferenceEquals(_acc, current)) _acc.Dispose();
                        _acc = merged;
                    }
                    _frames++;
                    ReportStatus();
                }
            }
            catch (Exception ex)
            {
                ReportText("抓取失败：" + ex.Message);
            }
            finally
            {
                if (_running)
                {
                    try
                    {
                        BeginInvoke((Action)delegate
                        {
                            if (!_closed) Finish();
                        });
                    }
                    catch
                    {
                        // 窗体已关闭
                    }
                }
            }
        }

        private void ReportStatus()
        {
            int height = 0;
            lock (_sync) if (_acc != null) height = _acc.Height;
            ReportText(string.Format("已拼接 {0} 帧 · 当前长度 {1} px · 继续滚动中…", _frames, height));
        }

        private void ReportText(string text)
        {
            if (_closed || IsDisposed) return;
            try
            {
                BeginInvoke((Action)delegate
                {
                    if (_closed) return;
                    _status.Text = text;
                });
            }
            catch
            {
                // 窗体已关闭
            }
        }

        // ───────── 手动模式 ─────────

        private void StartManual()
        {
            if (_running) return;
            _running = true;
            _autoBtn.Enabled = false;
            _manualBtn.Enabled = false;
            _doneBtn.Enabled = true;
            _hint.Text = "请自己滚动目标窗口，程序每 0.8 秒抓一帧并拼接";

            try
            {
                // 先把目标窗口拉回前台，保证用户滚轮作用在被截窗口而不是控制条
                Point center = new Point(_rect.Left + _rect.Width / 2, _rect.Top + _rect.Height / 2);
                NativeMethods.POINT pt;
                pt.X = center.X;
                pt.Y = center.Y;
                IntPtr hwnd = NativeMethods.GetAncestor(NativeMethods.WindowFromPoint(pt), NativeMethods.GA_ROOT);
                if (hwnd != IntPtr.Zero)
                {
                    NativeMethods.SetCursorPos(center.X, center.Y);
                    NativeMethods.SetForegroundWindow(hwnd);
                }
                lock (_sync) _acc = ScreenCapture.Capture(_rect);
                _frames = 1;
            }
            catch (Exception ex)
            {
                ReportText("抓取失败：" + ex.Message);
            }

            _manualTimer.Start();
        }

        private void CaptureOnce()
        {
            if (!_running || _acc == null) return;

            try
            {
                Bitmap frame = ScreenCapture.Capture(_rect);
                StitchEngine.MatchResult match = StitchEngine.Analyze(_acc, frame);

                if (match.SameAsPrevious || !match.HasNewContent)
                {
                    frame.Dispose();
                    return;
                }

                Bitmap merged = StitchEngine.Append(_acc, frame, match.Overlap);
                frame.Dispose();
                _acc.Dispose();
                _acc = merged;
                _frames++;
                _status.Text = string.Format("已拼接 {0} 帧 · 当前长度 {1} px", _frames, _acc.Height);
            }
            catch (Exception ex)
            {
                _status.Text = "抓取失败：" + ex.Message;
            }
        }

        // ───────── 收尾 ─────────

        private void Finish()
        {
            if (!_running && _acc == null) return;
            _running = false;
            _manualTimer.Stop();

            Bitmap result;
            lock (_sync)
            {
                result = _acc;
                _acc = null;
            }

            if (result == null)
            {
                Close();
                return;
            }

            EditorForm editor = new EditorForm(result);
            editor.Show();
            editor.Activate();
            editor.BringToFront();
            Close();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
            {
                _running = false;
                _manualTimer.Stop();
                Close();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _closed = true;
                _manualTimer.Stop();
                _manualTimer.Dispose();
                lock (_sync)
                {
                    if (_acc != null) { _acc.Dispose(); _acc = null; }
                }
            }
            base.Dispose(disposing);
        }
    }
}
