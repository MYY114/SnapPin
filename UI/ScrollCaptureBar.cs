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
        private static readonly Color Accent = UiTheme.Accent;
        private static readonly Color PageBack = Color.White;
        private static readonly Color Muted = UiTheme.Muted;
        private static readonly Color BorderColor = UiTheme.Line;

        private readonly Rectangle _rect;
        private readonly Label _status = new Label();
        private readonly Label _hint = new Label();
        private readonly Label _directionLabel = new Label();
        private readonly RadioButton _downRadio = new RadioButton();
        private readonly RadioButton _upRadio = new RadioButton();
        private readonly Button _autoBtn = new ActionButton { Primary = true };
        private readonly Button _manualBtn = new ActionButton();
        private readonly Button _doneBtn = new ActionButton { Primary = true };
        private readonly Button _cancelBtn = new ActionButton();

        private CancellationTokenSource _stop;
        private bool _finishRequested;
        private bool _running;
        private bool _manualMode;
        private bool _scrollUp;
        private bool _dragging;
        private Point _dragOffset;
        private bool _closed;
        private bool _escapeHotkeyRegistered;
        private const int EscapeHotkeyId = 0x5346;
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
            ClientSize = new Size(620, 120);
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
            if (h == IntPtr.Zero) return;
            try { Region = Region.FromHrgn(h); }
            finally { NativeMethods.DeleteObject(h); }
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
            _status.SetBounds(16, 12, 584, 22);
            _status.Text = "滚动截图    ·    " + _rect.Width + " × " + _rect.Height + " px";
            _status.ForeColor = Color.FromArgb(55, 58, 64);
            _status.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);

            _hint.SetBounds(16, 37, 584, 20);
            _hint.ForeColor = Muted;
            _hint.Font = new Font("Microsoft YaHei UI", 8.5f);

            _directionLabel.SetBounds(16, 72, 76, 24);
            _directionLabel.Text = "滚动方向";
            _directionLabel.ForeColor = Color.FromArgb(80, 86, 94);
            _directionLabel.TextAlign = ContentAlignment.MiddleLeft;

            _downRadio.SetBounds(94, 68, 72, 32);
            _downRadio.Text = "向下";
            _downRadio.TextAlign = ContentAlignment.MiddleCenter;
            _downRadio.Appearance = Appearance.Button;
            _downRadio.FlatStyle = FlatStyle.Flat;
            _downRadio.FlatAppearance.BorderColor = BorderColor;
            _downRadio.FlatAppearance.CheckedBackColor = UiTheme.Selected;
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

            _upRadio.SetBounds(165, 68, 72, 32);
            _upRadio.Text = "向上";
            _upRadio.TextAlign = ContentAlignment.MiddleCenter;
            _upRadio.Appearance = Appearance.Button;
            _upRadio.FlatStyle = FlatStyle.Flat;
            _upRadio.FlatAppearance.BorderColor = BorderColor;
            _upRadio.FlatAppearance.CheckedBackColor = UiTheme.Selected;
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

            _autoBtn.SetBounds(308, 68, 104, 32);
            _autoBtn.Text = "自动滚动";
            StyleAccent(_autoBtn);
            _autoBtn.Click += delegate { StartCapture(false); };

            _manualBtn.SetBounds(420, 68, 104, 32);
            _manualBtn.Text = "手动滚动";
            StyleFlat(_manualBtn);
            _manualBtn.Click += delegate { StartCapture(true); };

            _doneBtn.SetBounds(478, 68, 58, 32);
            _doneBtn.Text = "完成";
            _doneBtn.Enabled = false;
            _doneBtn.Visible = false;
            StyleFlat(_doneBtn);
            _doneBtn.Click += delegate { Finish(); };

            _cancelBtn.SetBounds(542, 68, 58, 32);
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

            _downRadio.BackColor = _downRadio.Checked ? UiTheme.Selected : normalBack;
            _downRadio.ForeColor = _downRadio.Checked ? Accent : normalFore;
            _upRadio.BackColor = _upRadio.Checked ? UiTheme.Selected : normalBack;
            _upRadio.ForeColor = _upRadio.Checked ? Accent : normalFore;
            _downRadio.FlatAppearance.BorderColor = _downRadio.Checked ? Accent : UiTheme.Line;
            _upRadio.FlatAppearance.BorderColor = _upRadio.Checked ? Accent : UiTheme.Line;
        }

        private void UpdateHint()
        {
            string direction = _scrollUp ? "向上" : "向下";
            if (_running)
            {
                if (_manualMode)
                    _hint.Text = "请自行" + direction + "滚动目标窗口，拼接满意后点“完成”";
                else
                    _hint.Text = "光标请停在被截窗口内，自动" + direction + "滚动中…（Enter 停止并编辑，Esc 取消）";
            }
            else
            {
                _hint.Text = "自动模式会" + direction + "滚动目标窗口。需要自己控制速度时，选择手动滚动。";
            }
        }

        // 事件处理和状态更新始终在 UI 线程；抓帧任务串行使用同一个会话。
        // 关闭只发出取消信号。最后一个任务完成后，由本方法释放图块。
        private async void StartCapture(bool manual)
        {
            if (_stop != null || _closed) return;
            _running = true;
            _manualMode = manual;
            _finishRequested = false;
            _stop = new CancellationTokenSource();
            CancellationToken token = _stop.Token;
            bool up = _scrollUp;
            _autoBtn.Enabled = _manualBtn.Enabled = _downRadio.Enabled = _upRadio.Enabled = false;
            _doneBtn.Visible = true;
            _doneBtn.Enabled = true;
            _doneBtn.Text = "完成并编辑";
            _doneBtn.SetBounds(398, 68, 126, 32);
            _autoBtn.Visible = _manualBtn.Visible = false;
            UpdateHint();
            if (!manual) RegisterStopHotkeys();

            using (var session = new StitchSession(up))
            {
                try
                {
                    Point center = new Point(_rect.Left + _rect.Width / 2, _rect.Top + _rect.Height / 2);
                    var pt = new NativeMethods.POINT { X = center.X, Y = center.Y };
                    NativeMethods.SetCursorPos(center.X, center.Y);
                    IntPtr hwnd = NativeMethods.GetAncestor(NativeMethods.WindowFromPoint(pt), NativeMethods.GA_ROOT);
                    if (hwnd != IntPtr.Zero) NativeMethods.SetForegroundWindow(hwnd);
                    if (!manual) await Task.Delay(220, token);
                    await GrabAsync(session, token);
                    int noNew = 0;
                    int delta = up ? 480 : -480;
                    for (int i = 0; manual || i < 400; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        _status.Text = string.Format(System.Globalization.CultureInfo.CurrentCulture, "已拼接 {0} 帧 · 当前长度 {1} px · {2}滚动中…",
                            session.Frames, session.Height, up ? "向上" : "向下");
                        if (!manual && !NativeMethods.PostWheel(NativeMethods.WindowFromPoint(pt), center.X, center.Y, delta))
                            NativeMethods.ScrollWheel(delta);

                        await Task.Delay(manual ? 800 : 420, token);
                        bool added = await GrabAsync(session, token);
                        token.ThrowIfCancellationRequested();
                        if (!manual && !added)
                        {
                            // 某些应用不响应窗口消息，补发一次真实滚轮。
                            NativeMethods.ScrollWheel(delta);
                            await Task.Delay(420, token);
                            added = await GrabAsync(session, token);
                        }
                        if (added) noNew = 0;
                        else if (!manual && ++noNew >= 3) break;
                    }
                    _finishRequested = true;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                catch (Exception ex)
                {
                    if (!_closed)
                    {
                        _finishRequested = session.Frames > 0;
                        UnregisterStopHotkeys();
                        MessageBox.Show(this, "抓取失败：" + ex.Message +
                            (_finishRequested ? "\n将保留已拼接的画面。" : ""), "SnapPin",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
                finally
                {
                    _running = false;
                    UnregisterStopHotkeys();
                }

                try
                {
                    if (!_finishRequested || _closed) return;
                    _doneBtn.Enabled = false;
                    _status.Text = "正在合成长截图…";
                    _hint.Text = "按 Esc 取消";
                    // 第一次等待尚未结束时按 Enter 也能拿到第一帧。
                    if (session.Frames == 0) await GrabAsync(session, CancellationToken.None);
                    if (_closed) return;
                    Bitmap result = await Task.Run(() => session.Finish());
                    EditorForm editor = null;
                    try
                    {
                        if (_closed || result == null) return;
                        editor = new EditorForm(result);
                        result = null;
                        editor.Show();
                        editor.Activate();
                        editor.BringToFront();
                        editor = null;
                    }
                    finally
                    {
                        editor?.Dispose();
                        result?.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    if (!_closed) MessageBox.Show(this, "长截图生成失败：" + ex.Message, "SnapPin",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                finally
                {
                    _stop.Dispose();
                    _stop = null;
                    if (!_closed) Close();
                }
            }
        }

        private Task<bool> GrabAsync(StitchSession session, CancellationToken token)
        {
            return Task.Run(() =>
            {
                using (Bitmap frame = ScreenCapture.Capture(_rect))
                    return session.TryAdd(frame);
            }, token);
        }

        private void RegisterStopHotkeys()
        {
            if (_enterHotkeyRegistered || !IsHandleCreated) return;
            try
            {
                // 自动滚动时目标窗口会拿到前台焦点，必须用全局热键才能收到 Enter。
                _enterHotkeyRegistered = NativeMethods.RegisterHotKey(
                    Handle, EnterHotkeyId, NativeMethods.MOD_NOREPEAT, (uint)Keys.Enter);
                _escapeHotkeyRegistered = NativeMethods.RegisterHotKey(
                    Handle, EscapeHotkeyId, NativeMethods.MOD_NOREPEAT, (uint)Keys.Escape);
                if (!_enterHotkeyRegistered || !_escapeHotkeyRegistered)
                    _hint.Text = "全局快捷键被占用，可点击“完成”进入编辑或“取消”退出。";
            }
            catch
            {
                _enterHotkeyRegistered = false;
            }
        }

        private void UnregisterStopHotkeys()
        {
            if (_escapeHotkeyRegistered)
            {
                _escapeHotkeyRegistered = false;
                if (IsHandleCreated) NativeMethods.UnregisterHotKey(Handle, EscapeHotkeyId);
            }
            if (!_enterHotkeyRegistered) return;
            _enterHotkeyRegistered = false;
            try { if (IsHandleCreated) NativeMethods.UnregisterHotKey(Handle, EnterHotkeyId); }
            catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == EscapeHotkeyId)
            {
                Close();
                return;
            }
            if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == EnterHotkeyId)
            {
                if (_running) Finish();
                return;
            }
            base.WndProc(ref m);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if ((keyData & Keys.KeyCode) == Keys.Enter && _running)
            {
                Finish();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void Finish()
        {
            if (!_running) return;
            _running = false;
            _finishRequested = true;
            _doneBtn.Enabled = false;
            _status.Text = "正在结束滚动…";
            UnregisterStopHotkeys();
            _stop.Cancel();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_closed)
            {
                _closed = true;
                _running = false;
                UnregisterStopHotkeys();
                _stop?.Cancel();
            }
            base.Dispose(disposing);
        }
    }
}
