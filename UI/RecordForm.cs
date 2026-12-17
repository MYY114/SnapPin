using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SnapPin
{
    internal sealed class RecordForm : Form
    {
        private static RecordForm _active;
        private readonly Rectangle _area;
        private readonly Label _status = new Label();
        private readonly Label _hint = new Label();
        private readonly OptionPicker _format = new OptionPicker("格式"), _fps = new OptionPicker("帧率"), _camera = new OptionPicker("摄像头");
        private readonly CheckBox _pointer = new CheckBox(), _keys = new CheckBox();
        private readonly ActionButton _primary = new ActionButton { Primary = true }, _other = new ActionButton();
        private readonly Panel _settings = new Panel();
        private readonly System.Windows.Forms.Timer _clock = new System.Windows.Forms.Timer { Interval = 250 };
        private readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        private Recording _job;
        private bool _starting, _finishing, _hotkey, _cameraReady, _allowClose, _disposed;
        private static readonly int[] Rates = { 12, 20, 30 };
        private const int StopId = 0x5128;
        [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

        public static bool Open(Rectangle area)
        {
            if (_active != null && !_active.IsDisposed) { _active.Activate(); return false; }
            if (area.Width < 64 || area.Height < 64 || (long)area.Width * area.Height > 9000000)
            {
                MessageBox.Show("请选择至少 64 × 64、不超过 900 万像素的录制区域。","SnapPin");
                return false;
            }
            _active = new RecordForm(area);
            _active.Show();
            return true;
        }

        public RecordForm(Rectangle area)
        {
            _area = area;
            Text = "SnapPin   ·   区域录屏";
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            MaximizeBox = MinimizeBox = false;
            TopMost = true;
            ShowInTaskbar = true;
            Font = new Font("Microsoft YaHei UI",9f);
            BackColor = Color.White;
            ForeColor = UiTheme.Ink;
            ClientSize = new Size(488,270);
            _status.Text = "录制区域    " + area.Width + " × " + area.Height;
            _status.Font = new Font(Font.FontFamily,12f,FontStyle.Bold);
            _status.SetBounds(18,17,450,30);
            _settings.SetBounds(20,60,448,104);
            _settings.Controls.Add(new Label {Text="格式", Bounds=new Rectangle(0,4,44,25)});
            _settings.Controls.Add(new Label {Text="帧率", Bounds=new Rectangle(194,4,50,25)});
            _settings.Controls.Add(new Label {Text="摄像头", Bounds=new Rectangle(0,43,64,25)});
            _format.SetBounds(65,0,100,24);
            _fps.SetBounds(245,0,203,24);
            _camera.SetBounds(65,39,383,24);
            _format.Items.AddRange(new object[]{"MP4","GIF"});
            _fps.Items.AddRange(new object[]{"12 FPS   节省资源","20 FPS   标准","30 FPS   流畅"});
            _camera.Items.Add("关闭");
            _format.SelectedIndex = _camera.SelectedIndex = 0;
            _fps.SelectedIndex = 1;
            _format.SelectedIndexChanged += delegate
            {
                _fps.Enabled = _format.SelectedIndex == 0;
                _fps.SelectedIndex = _fps.Enabled ? 1 : 0;
                _hint.Text = _fps.Enabled ? "仅录画面，不录声音。结束后可预览和裁剪。" : "GIF 最长边 960 像素，建议录制较短内容。";
            };
            _camera.DropDown += FindCameras;
            _camera.SelectedIndexChanged += delegate
            {
                _hint.Text = _camera.SelectedIndex > 0
                    ? "摄像头将叠加在右下角，录制期间不能暂停。"
                    : "仅录画面，不录声音。结束后可预览和裁剪。";
            };
            _pointer.Text = "显示鼠标指针";
            _pointer.Checked = true;
            _pointer.SetBounds(0,78,155,24);
            _keys.Text = "显示鼠标点击和组合键";
            _keys.SetBounds(193,78,250,24);
            _settings.Controls.AddRange(new Control[]{_format,_fps,_camera,_pointer,_keys});
            _hint.Text = "仅录画面，不录声音。结束后可预览和裁剪。";
            _hint.ForeColor = UiTheme.Muted;
            _hint.SetBounds(18,179,455,26);
            _other.SetBounds(256,215,92,36);
            _other.Text = "取消";
            _primary.SetBounds(358,215,110,36);
            _primary.Text = "开始录制";
            _primary.Click += delegate { if (_job == null) StartRecording(); else Finish(); };
            _other.Click += delegate
            {
                if (_job == null) { Close(); return; }
                _job.Paused = !_job.Paused;
                _other.Text = _job.Paused ? "继续" : "暂停";
                Tick();
            };
            Controls.AddRange(new Control[]{_settings,_status,_hint,_other,_primary});
            _clock.Tick += delegate { Tick(); };
            KeyPreview = true;
            KeyDown += (s,e) => { if (e.KeyCode == Keys.Escape && _job == null) Close(); };
            PositionBar();
            Shown += delegate { RecordingEdge.ShowBounds(this,_area); };
        }

        private void PositionBar()
        {
            Rectangle wa = Screen.FromRectangle(_area).WorkingArea;
            int x = _area.Right - Width, y = _area.Bottom + 10;
            if (y + Height > wa.Bottom) y = _area.Top - Height - 10;
            if (y < wa.Top)
            {
                y = _area.Top + 6;
                if (_area.Right + 10 + Width < wa.Right) x = _area.Right + 10;
                else if (_area.Left - Width - 10 >= wa.Left) x = _area.Left - Width - 10;
            }
            Location = new Point(Math.Max(wa.Left,Math.Min(x,wa.Right-Width)),Math.Max(wa.Top,Math.Min(y,wa.Bottom-Height)));
        }

        private async void FindCameras(object sender, EventArgs e)
        {
            if (_cameraReady || _starting) return;
            _cameraReady = true;
            _hint.Text = "正在查找摄像头…";
            var token = _cancel.Token;
            try
            {
                var names = await Task.Run(() => Video.Cameras(token),token);
                if (IsDisposed || _starting) return;
                _camera.DroppedDown = false;
                foreach (string name in names) _camera.Items.Add(name);
                _hint.Text = names.Count == 0 ? "未检测到摄像头，可继续录屏。" : "摄像头画面会叠加在右下角。";
                if (names.Count > 0 && _camera.Focused) _camera.DroppedDown = true;
            }
            catch (Exception ex) { if (!IsDisposed) _hint.Text = ex.Message; }
        }

        private async void StartRecording()
        {
            if (_starting) return;
            if (!File.Exists(Video.Encoder)) { _hint.Text = "未找到 tools\\ffmpeg.exe，请完整解压绿色版。"; return; }
            _starting = true;
            _primary.Enabled = _settings.Visible = false;
            _other.Text = "取消";
            _other.SetBounds(214,12,78,34);
            _primary.SetBounds(302,12,108,34);
            _status.SetBounds(12,16,200,30);
            _hint.SetBounds(14,53,406,23);
            ClientSize = new Size(424,81);
            PositionBar();
            _hotkey = NativeMethods.RegisterHotKey(Handle,StopId,NativeMethods.MOD_NOREPEAT,(uint)Keys.F9);
            bool excluded = false;
            try { excluded = SetWindowDisplayAffinity(Handle,0x11); } catch (EntryPointNotFoundException) { }
            _hint.Text = _hotkey ? "按 F9 或点击结束，进入裁剪" : "F9 已被占用，请点击结束按钮";
            if (!excluded && Bounds.IntersectsWith(_area)) _hint.Text += "  ·  请将控制条拖出选区";
            var token = _cancel.Token;
            string temp = null;
            try
            {
                for (int i=3; i>0; i--)
                {
                    _status.Text = i + " 秒后录制";
                    await Task.Delay(1000, token);
                }
                token.ThrowIfCancellationRequested();
                _job = new Recording(_area,Rates[_fps.SelectedIndex])
                {
                    Hints = _keys.Checked, Pointer = _pointer.Checked,
                    Camera = _camera.SelectedIndex > 0 ? _camera.Text : null
                };
                temp = _job.FilePath;
                _other.Text = _job.Camera == null ? "暂停" : "摄像中";
                _other.Enabled = _job.Camera == null;
                _primary.Text = "结束录制";
                _primary.Enabled = true;
                Tick();
                _clock.Start();
                await Task.Run(() => _job.Encode(token),token);
                if (IsDisposed || token.IsCancellationRequested) return;
                _clock.Stop();
                var editor = new ClipForm(temp,_job.Duration,_format.SelectedIndex == 1);
                editor.Show();
                temp = null;
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!IsDisposed) MessageBox.Show(this, ex.Message, "录制失败",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
            finally
            {
                _allowClose = true;
                Video.Remove(temp);
                _finishing = true;
                if (!IsDisposed) Close();
            }
        }

        private void Tick()
        {
            if (_job == null || _finishing) return;
            Color color = _job.Paused ? UiTheme.Accent : UiTheme.Danger;
            if (_status.ForeColor != color) _status.ForeColor = color;
            foreach (var edge in OwnedForms)
                if (edge is RecordingEdge && edge.BackColor != color) edge.BackColor = color;
            var t = TimeSpan.FromSeconds(_job.Duration);
            _status.Text = (_job.Paused ? "已暂停   " : "●  REC   ") + (int)t.TotalMinutes + ":" + t.Seconds.ToString("00",System.Globalization.CultureInfo.InvariantCulture);
        }

        private void Finish()
        {
            if (_job == null || _finishing) return;
            _finishing = true;
            _other.Enabled = _primary.Enabled = false;
            _status.Text = "正在完成…";
            _job.Stopping = true;
            _cancel.CancelAfter(20000);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowClose && _job != null && e.CloseReason == CloseReason.ApplicationExitCall)
            {
                e.Cancel = true;
                Activate();
                _hint.Text = "录制尚未保存，请先结束录制并导出，再退出 SnapPin。";
                return;
            }
            if (!_allowClose && _job != null && e.CloseReason == CloseReason.UserClosing && !_job.Stopping)
            { e.Cancel = true; Finish(); return; }
            if (!_allowClose && _job != null && _job.Stopping && _clock.Enabled && e.CloseReason == CloseReason.UserClosing)
            { e.Cancel = true; return; }
            base.OnFormClosing(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == StopId)
            {
                if (_job == null) Close(); else Finish();
                return;
            }
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true;
                if (_active == this) _active = null;
                if (_hotkey && IsHandleCreated) NativeMethods.UnregisterHotKey(Handle, StopId);
                _clock.Dispose();
                _cancel.Cancel();
                _cancel.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
