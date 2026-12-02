using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>长截图的抓帧/拼接控制条。支持自动/手动滚动，并可选择向下或向上拼接。</summary>
    internal sealed class ScrollCaptureBar : Form
    {
        private static readonly Color Accent = Color.FromArgb(30, 136, 229);
        private static readonly Color PageBack = Color.FromArgb(247, 248, 250);
        private static readonly Color Muted = Color.FromArgb(120, 126, 134);
        private static readonly Color BorderColor = Color.FromArgb(214, 218, 224);

        private readonly Rectangle _rect;
        private readonly Label _status = new Label();
        private readonly Label _hint = new Label();
        private readonly Label _directionLabel = new Label();
        private readonly RadioButton _downRadio = new RadioButton();
        private readonly RadioButton _upRadio = new RadioButton();
        private readonly Button _autoBtn = new Button();
        private readonly Button _manualBtn = new Button();
        private readonly Button _doneBtn = new Button();
        private readonly Button _cancelBtn = new Button();

        private Bitmap _acc;
        private bool _running;
        private bool _manualMode;
        private bool _scrollUp;
        private int _frames;
        private int _noNew;
        private bool _dragging;
        private Point _dragOffset;
        private readonly System.Windows.Forms.Timer _manualTimer = new System.Windows.Forms.Timer();
        private readonly object _sync = new object();
        private bool _closed;
        private Task _autoTask;
        private bool _enterHotkeyRegistered;

        private const int EnterHotkeyId = 0x5345;

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);

        public ScrollCaptureBar(Rectangle screenRect)
        {
            _rect = screenRect;

            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "SnapPin 长截图";
            BackColor = PageBack;
            ForeColor = Color.FromArgb(45, 48, 54);
            Font = new Font("Microsoft YaHei UI", 9f);
            ClientSize = new Size(620, 108);
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            Point anchor = new Point(screenRect.Right - ClientSize.Width, screenRect.Bottom + 8);
            Rectangle wa = Screen.FromRectangle(screenRect).WorkingArea;
            if (anchor.Y + Height > wa.Bottom) anchor.Y = screenRect.Top - Height - 8;
            if (anchor.X < wa.Left) anchor.X = wa.Left;
            if (anchor.Y < wa.Top) anchor.Y = wa.Top;
            Location = anchor;

            BuildUi();
            ApplyRoundedRegion();

            MouseDown += DragStart;
            MouseMove += DragMove;
            MouseUp += DragEnd;
            _status.MouseDown += DragStart;
            _status.MouseMove += DragMove;
            _status.MouseUp += DragEnd;
            _hint.MouseDown += DragStart;
            _hint.MouseMove += DragMove;
            _hint.MouseUp += DragEnd;
            _directionLabel.MouseDown += DragStart;
            _directionLabel.MouseMove += DragMove;
            _directionLabel.MouseUp += DragEnd;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen pen = new Pen(Color.FromArgb(219, 223, 229)))
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        private void ApplyRoundedRegion()
        {
            IntPtr h = CreateRoundRectRgn(0, 0, Width + 1, Height + 1, 12, 12);
            Region old = Region;
            Region = Region.FromHrgn(h);
            if (old != null) old.Dispose();
        }

        private void DragStart(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _dragging = true;
            Point p = PointToClient(Cursor.Position);
            _dragOffset = p;
        }

        private void DragMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            Point p = Cursor.Position;
            Location = new Point(p.X - _dragOffset.X, p.Y - _dragOffset.Y);
        }

        private void DragEnd(object sender, MouseEventArgs e)
        {
            _dragging = false;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            _autoBtn.Focus();
        }

        private void BuildUi()
        {
            _status.SetBounds(14, 10, 592, 20);
            _status.Text = "长截图  ·  选区 " + _rect.Width + " × " + _rect.Height + "  准备就绪";
            _status.ForeColor = Color.FromArgb(55, 58, 64);
            _status.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);

            _hint.SetBounds(14, 31, 592, 18);
            _hint.ForeColor = Muted;
            _hint.Font = new Font("Microsoft YaHei UI", 8.5f);

            _directionLabel.SetBounds(14, 64, 82, 24);
            _directionLabel.Text = "滚动方向";
            _directionLabel.ForeColor = Color.FromArgb(80, 86, 94);
            _directionLabel.TextAlign = ContentAlignment.MiddleLeft;

            _downRadio.SetBounds(98, 62, 72, 28);
            _downRadio.Text = "向下";
            _downRadio.TextAlign = ContentAlignment.MiddleCenter;
            _downRadio.Appearance = Appearance.Button;
            _downRadio.FlatStyle = FlatStyle.Flat;
            _downRadio.FlatAppearance.BorderColor = BorderColor;
            _downRadio.FlatAppearance.CheckedBackColor = Accent;
            _downRadio.BackColor = Color.White;
            _downRadio.ForeColor = Color.FromArgb(55, 58, 64);
            _downRadio.Checked = true;
            _downRadio.CheckedChanged += delegate
            {
                if (_downRadio.Checked)
                {
                    _scrollUp = false;
                    UpdateDirectionStyle();
                    UpdateHint();
                }
            };

            _upRadio.SetBounds(174, 62, 72, 28);
            _upRadio.Text = "向上";
            _upRadio.TextAlign = ContentAlignment.MiddleCenter;
            _upRadio.Appearance = Appearance.Button;
            _upRadio.FlatStyle = FlatStyle.Flat;
            _upRadio.FlatAppearance.BorderColor = BorderColor;
            _upRadio.FlatAppearance.CheckedBackColor = Accent;
            _upRadio.BackColor = Color.White;
            _upRadio.ForeColor = Color.FromArgb(55, 58, 64);
            _upRadio.CheckedChanged += delegate
            {
                if (_upRadio.Checked)
                {
                    _scrollUp = true;
                    UpdateDirectionStyle();
                    UpdateHint();
                }
            };

            _autoBtn.SetBounds(264, 62, 100, 30);
            _autoBtn.Text = "自动滚动";
            StyleAccent(_autoBtn);
            _autoBtn.Click += delegate { StartAuto(); };

            _manualBtn.SetBounds(370, 62, 100, 30);
            _manualBtn.Text = "手动滚动";
            StyleFlat(_manualBtn);
            _manualBtn.Click += delegate { StartManual(); };

            _doneBtn.SetBounds(478, 62, 58, 30);
            _doneBtn.Text = "完成";
            _doneBtn.Enabled = false;
            StyleFlat(_doneBtn);
            _doneBtn.Click += delegate { Finish(); };

            _cancelBtn.SetBounds(542, 62, 58, 30);
            _cancelBtn.Text = "取消";
            StyleFlat(_cancelBtn);
            _cancelBtn.Click += delegate
            {
                _running = false;
                Close();
            };

            Controls.Add(_status);
            Controls.Add(_hint);
            Controls.Add(_directionLabel);
            Controls.Add(_downRadio);
            Controls.Add(_upRadio);
            Controls.Add(_autoBtn);
            Controls.Add(_manualBtn);
            Controls.Add(_doneBtn);
            Controls.Add(_cancelBtn);

            _manualTimer.Interval = 800;
            _manualTimer.Tick += delegate { CaptureOnce(); };

            AcceptButton = _autoBtn;
            CancelButton = _cancelBtn;
            UpdateDirectionStyle();
            UpdateHint();
        }

        private static void StyleAccent(Button b)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = Accent;
            b.ForeColor = Color.White;
            b.Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold);
            b.Cursor = Cursors.Hand;
        }

        private static void StyleFlat(Button b)
        {
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = BorderColor;
            b.FlatAppearance.BorderSize = 1;
            b.BackColor = Color.White;
            b.ForeColor = Color.FromArgb(55, 58, 64);
            b.Font = new Font("Microsoft YaHei UI", 8.8f);
            b.Cursor = Cursors.Hand;
        }

        private void UpdateDirectionStyle()
        {
            Color normalBack = Color.White;
            Color normalFore = Color.FromArgb(55, 58, 64);

            _downRadio.BackColor = _downRadio.Checked ? Accent : normalBack;
            _downRadio.ForeColor = _downRadio.Checked ? Color.White : normalFore;
            _upRadio.BackColor = _upRadio.Checked ? Accent : normalBack;
            _upRadio.ForeColor = _upRadio.Checked ? Color.White : normalFore;
            _downRadio.FlatAppearance.BorderSize = _downRadio.Checked ? 0 : 1;
            _upRadio.FlatAppearance.BorderSize = _upRadio.Checked ? 0 : 1;
        }

        private void UpdateHint()
        {
            string direction = _scrollUp ? "向上" : "向下";
            if (_running)
            {
                if (_manualMode)
                    _hint.Text = "请自己向" + direction + "滚动目标窗口，拼接满意后点“完成”";
                else
                    _hint.Text = "光标请停在被截窗口内，自动" + direction + "滚动中…（Enter 停止并编辑，Esc 取消）";
            }
            else
            {
                _hint.Text = "自动模式：光标停在被截窗口内，程序会自己" + direction + "滚动并拼接";
            }
        }

        // ───────── 自动模式 ─────────

        private void StartAuto()
        {
            if (_running) return;
            _running = true;
            _manualMode = false;
            SetRunningState();
            UpdateHint();
            TryRegisterEnterHotkey();

            _autoTask = Task.Run((Action)AutoLoop);
        }

        private void TryRegisterEnterHotkey()
        {
            if (_enterHotkeyRegistered || !IsHandleCreated) return;
            try
            {
                // 自动滚动时目标窗口会拿到前台焦点，必须用全局热键才能收到 Enter。
                _enterHotkeyRegistered = NativeMethods.RegisterHotKey(
                    Handle, EnterHotkeyId, 0, (uint)Keys.Enter);
            }
            catch
            {
                _enterHotkeyRegistered = false;
            }
        }

        private void UnregisterEnterHotkey()
        {
            if (!_enterHotkeyRegistered) return;
            _enterHotkeyRegistered = false;
            try { NativeMethods.UnregisterHotKey(Handle, EnterHotkeyId); }
            catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == EnterHotkeyId)
            {
                if (_running) StopAutoAndFinish();
                return;
            }
            base.WndProc(ref m);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if ((keyData & Keys.KeyCode) == Keys.Enter && _running)
            {
                StopAutoAndFinish();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void StopAutoAndFinish()
        {
            if (!_running) return;
            _running = false;
            _manualTimer.Stop();
            _status.Text = "已停止滚动，正在进入编辑…";
            UpdateHint();
            _hint.Text = "已停止自动滚动，正在打开编辑界面…";
            Finish();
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
                    int delta = _scrollUp ? 480 : -480;
                    bool posted = NativeMethods.PostWheel(child, center.X, center.Y, delta);
                    if (!posted) NativeMethods.ScrollWheel(delta);
                    Thread.Sleep(420);
                    if (!_running)
                    {
                        break;
                    }

                    Bitmap frame = ScreenCapture.Capture(_rect);
                    StitchEngine.MatchResult match;
                    Bitmap current;
                    lock (_sync) current = _acc;
                    if (current == null)
                    {
                        frame.Dispose();
                        break;
                    }

                    match = _scrollUp
                        ? StitchEngine.AnalyzeUp(current, frame)
                        : StitchEngine.Analyze(current, frame);

                    // 有些程序只接受真实滚轮输入，PostMessage 不生效；此时补发一次 SendInput。
                    if (match.SameAsPrevious || !match.HasNewContent)
                    {
                        frame.Dispose();
                        NativeMethods.ScrollWheel(delta);
                        Thread.Sleep(420);
                        if (!_running) break;
                        frame = ScreenCapture.Capture(_rect);
                        match = _scrollUp
                            ? StitchEngine.AnalyzeUp(current, frame)
                            : StitchEngine.Analyze(current, frame);
                    }

                    if (!_running)
                    {
                        frame.Dispose();
                        break;
                    }

                    if (match.SameAsPrevious || !match.HasNewContent)
                    {
                        frame.Dispose();
                        _noNew++;
                        if (_noNew >= 3) break;
                        continue;
                    }

                    _noNew = 0;
                    Bitmap merged = _scrollUp
                        ? StitchEngine.AppendUp(current, frame, match.Overlap)
                        : StitchEngine.Append(current, frame, match.Overlap);
                    frame.Dispose();

                    lock (_sync)
                    {
                        if (!_running)
                        {
                            merged.Dispose();
                            break;
                        }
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
            ReportText(string.Format("已拼接 {0} 帧 · 当前长度 {1} px · 继续{2}滚动中…",
                _frames, height, _scrollUp ? "向上" : "向下"));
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
            _manualMode = true;
            SetRunningState();
            UpdateHint();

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

        private void SetRunningState()
        {
            _autoBtn.Enabled = false;
            _manualBtn.Enabled = false;
            _downRadio.Enabled = false;
            _upRadio.Enabled = false;
            _doneBtn.Enabled = true;
        }

        private void CaptureOnce()
        {
            if (!_running || _acc == null) return;

            try
            {
                Bitmap frame = ScreenCapture.Capture(_rect);
                StitchEngine.MatchResult match = _scrollUp
                    ? StitchEngine.AnalyzeUp(_acc, frame)
                    : StitchEngine.Analyze(_acc, frame);

                if (match.SameAsPrevious || !match.HasNewContent)
                {
                    frame.Dispose();
                    return;
                }

                Bitmap merged = _scrollUp
                    ? StitchEngine.AppendUp(_acc, frame, match.Overlap)
                    : StitchEngine.Append(_acc, frame, match.Overlap);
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
            UnregisterEnterHotkey();

            // 自动循环可能正处在抓帧/拼接中，先等它退出，避免关闭时释放 _acc 产生竞态。
            Task auto = _autoTask;
            _autoTask = null;
            if (auto != null && !auto.IsCompleted)
            {
                try { auto.Wait(3000); }
                catch { }
            }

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
            if (e.KeyCode == Keys.Enter && _running)
            {
                e.SuppressKeyPress = true;
                StopAutoAndFinish();
                return;
            }
            if (e.KeyCode == Keys.Escape)
            {
                _running = false;
                _manualTimer.Stop();
                UnregisterEnterHotkey();
                Close();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _closed = true;
                _running = false;
                UnregisterEnterHotkey();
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
