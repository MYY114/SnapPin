using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SnapPin
{
    internal sealed class TrimBar : Control
    {
        public readonly double Duration;
        public double From { get; private set; }
        public double To { get; private set; }
        public double Position;
        public event Action Seek;
        private int _drag;
        public TrimBar(double duration)
        {
            Duration = To = duration;
            DoubleBuffered = true;
            BackColor = Color.White;
            Cursor = Cursors.Hand;
            AccessibleName = "拖动两端裁剪，单击中间预览";
        }
        private int X(double t) => 12 + (int)Math.Round((Width-24)*t/Duration);
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int a = X(From), b = X(To);
            UiTheme.Fill(g,new Rectangle(6,9,Width-12,32),6,UiTheme.Surface);
            using (var fill = new SolidBrush(UiTheme.Selected))
                g.FillRectangle(fill,a,9,Math.Max(b-a,1),32);
            using (var pen = new Pen(Color.FromArgb(173,191,223)))
                for (int i=12;i<Width-12;i+=10) g.DrawLine(pen,i,29,i,37);
            using (var pen = new Pen(UiTheme.Accent,2))
                g.DrawRectangle(pen,a,9,Math.Max(b-a,1),32);
            foreach (int edge in new[]{a,b})
            {
                UiTheme.Fill(g,new Rectangle(edge-6,7,12,36),4,UiTheme.Accent);
                g.DrawLine(Pens.White,edge,19,edge,31);
            }
            using (var pen = new Pen(UiTheme.Danger,2)) g.DrawLine(pen,X(Position),2,X(Position),48);
        }

        internal void SetRange(double start, double end)
        {
            double min = Math.Min(0.1,Duration);
            From = Math.Max(0,Math.Min(start,Duration-min));
            To = Math.Min(Duration,Math.Max(From+min,end));
            Position = Math.Max(From,Math.Min(To,Position));
            Invalidate();
        }

        private void UpdateAt(int x)
        {
            double t = Math.Max(0,Math.Min(Duration,(x-12)*Duration/(Width-24)));
            if (_drag == 1) { SetRange(Math.Min(t,To-Math.Min(0.1,Duration)),To); Position=From; }
            else if (_drag == 2) { SetRange(From,t); Position=To; }
            else Position = Math.Max(From,Math.Min(To,t));
            Invalidate();
            Seek?.Invoke();
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            int a = Math.Abs(e.X-X(From)), b = Math.Abs(e.X-X(To));
            _drag = Math.Min(a,b) > 9 ? 3 : a < b ? 1 : 2;
            Capture = true;
            UpdateAt(e.X);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_drag != 0 && Capture) UpdateAt(e.X);
        }
        protected override void OnMouseUp(MouseEventArgs e) { _drag=0; Capture=false; }
    }

    internal sealed class ClipForm : Form
    {
        private const int W = 640, H = 320;
        private readonly string _file;
        private readonly TrimBar _range;
        private readonly PictureBox _view = new PictureBox();
        private readonly Label _times = new Label();
        private readonly ActionButton _play = new ActionButton { Text="播放" };
        private readonly ActionButton _save = new ActionButton { Text="导出", Primary=true };
        private readonly ActionButton _reset = new ActionButton { Text="还原范围" };
        private readonly OptionPicker _format = new OptionPicker("导出格式");
        private readonly System.Windows.Forms.Timer _seek = new System.Windows.Forms.Timer { Interval=160 };
        private readonly CancellationTokenSource _close = new CancellationTokenSource();
        private CancellationTokenSource _reader;
        private bool _saving, _saved, _disposed;
        private readonly Bitmap _image = new Bitmap(W,H,PixelFormat.Format24bppRgb);
        private readonly SemaphoreSlim _previewGate = new SemaphoreSlim(1);

        public ClipForm(string path, double duration, bool gif)
        {
            _file = path;
            Text = "SnapPin   ·   录制预览与裁剪";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            Font = new Font("Microsoft YaHei UI",9f);
            BackColor = Color.White;
            ClientSize = new Size(680,525);
            _view.SetBounds(20,18,W,H);
            _view.BackColor = Color.FromArgb(28,35,49);
            _view.Image = _image;
            _range = new TrimBar(duration);
            _range.SetBounds(14,350,652,52);
            _range.Seek += QueuePreview;
            _times.SetBounds(20,406,640,31);
            _times.ForeColor = UiTheme.Muted;
            _play.SetBounds(20,458,82,38);
            _reset.SetBounds(110,458,97,38);
            _format.SetBounds(426,464,100,30);
            _format.Items.AddRange(new object[]{"MP4","GIF"});
            _format.SelectedIndex = gif ? 1 : 0;
            _save.SetBounds(538,458,122,38);
            Controls.AddRange(new Control[]{_view,_range,_times,_play,_reset,_format,_save});
            _play.Click += delegate
            {
                if (_reader != null && _play.Text=="暂停") { StopPreview(); return; }
                if (_range.Position >= _range.To-0.1) _range.Position=_range.From;
                Preview(true);
            };
            _reset.Click += delegate { _range.SetRange(0,duration); _range.Position=0; QueuePreview(); };
            _save.Click += delegate { SaveClip(); };
            _seek.Tick += delegate { _seek.Stop(); Preview(false); };
            Shown += delegate { UpdateTimes(); Preview(false); };
            UpdateTimes();
        }

        private static string Stamp(double t) => (int)(t/60) + ":" + (t%60).ToString("00.0",System.Globalization.CultureInfo.InvariantCulture);
        private void UpdateTimes()
        {
            _times.Text = "选区  " + Stamp(_range.From) + "  –  " + Stamp(_range.To) +
                "     ·     时长  " + Stamp(_range.To-_range.From) + "     ·     拖动蓝色手柄裁剪，单击时间轴预览";
        }
        private void StopPreview()
        {
            _seek.Stop();
            _reader?.Cancel();
            _reader=null;
            _play.Text="播放";
        }
        private void QueuePreview()
        {
            StopPreview();
            UpdateTimes();
            _seek.Start();
        }

        private async void Preview(bool play)
        {
            StopPreview();
            var reader = _reader = new CancellationTokenSource();
            var token = reader.Token;
            var start = Math.Max(_range.From, Math.Min(_range.Position, _range.To-0.09));
            bool entered = false;
            try
            {
                await _previewGate.WaitAsync(token);
                entered = true;
                token.ThrowIfCancellationRequested();
                _play.Text = play ? "暂停" : "播放";
                string args = "-nostdin -threads 1 -ss " + Video.Seconds(start) + " -i " + Video.Quote(_file) +
                    (play ? " -t " + Video.Seconds(_range.To-start) : " -frames:v 1") +
                    " -vf \"" + (play ? "fps=12:round=up," : "") + "scale=640:320:force_original_aspect_ratio=decrease,pad=640:320:(ow-iw)/2:(oh-ih)/2\" -an -pix_fmt bgr24 -f rawvideo -threads 1 pipe:1";
                using (var p = Video.Spawn(args,false,true))
                using (token.Register(() => Video.Kill(p)))
                {
                    var errors = p.StandardError.ReadToEndAsync();
                    byte[] data = new byte[W*H*3];
                    var stream = p.StandardOutput.BaseStream;
                    int frame = 0;
                    var time = new Stopwatch();
                    while (!token.IsCancellationRequested)
                    {
                        bool more = await Task.Run(() => ReadFrame(stream,data), token);
                        token.ThrowIfCancellationRequested();
                        if (!more) break;
                        if (frame == 0) time.Start();
                        int delay = (int)(frame*1000L/12-time.ElapsedMilliseconds);
                        if (delay > 0) await Task.Delay(delay,token);
                        token.ThrowIfCancellationRequested();
                        var bits = _image.LockBits(new Rectangle(0,0,W,H),ImageLockMode.WriteOnly,_image.PixelFormat);
                        try { Marshal.Copy(data,0,bits.Scan0,data.Length); }
                        finally { _image.UnlockBits(bits); }
                        _view.Invalidate();
                        if (play) { _range.Position=Math.Min(_range.To,start+frame/12.0); _range.Invalidate(); }
                        frame++;
                    }
                    await errors;
                    if (token.IsCancellationRequested) return;
                    if (frame==0) _times.Text="未读取到预览帧，可移动时间轴后重试。";
                    else if (play) { _range.Position=_range.To; _range.Invalidate(); }
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!token.IsCancellationRequested) _times.Text=ex.Message; }
            finally
            {
                if (entered) _previewGate.Release();
                if (_disposed && !_saving) Video.Remove(_file);
                if (_reader==reader) { _reader=null; _play.Text="播放"; }
                reader.Dispose();
            }
        }

        internal static bool ReadFrame(Stream stream, byte[] bytes)
        {
            int offset = 0;
            while (offset < bytes.Length)
            {
                int n=stream.Read(bytes,offset,bytes.Length-offset);
                if (n==0) return false;
                offset+=n;
            }
            return true;
        }

        private async void SaveClip()
        {
            if (_saving) return;
            StopPreview();
            bool gif = _format.SelectedIndex == 1;
            string ext = gif ? "gif" : "mp4";
            using (var dlg = new SaveFileDialog { Filter=ext.ToUpperInvariant()+"|*."+ext,
                DefaultExt=ext, FileName="SnapPin_"+DateTime.Now.ToString("yyyyMMdd_HHmmss",System.Globalization.CultureInfo.InvariantCulture)+"."+ext,
                InitialDirectory=AppSettings.Current.SaveDir })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string dest=dlg.FileName;
                if (!Path.GetExtension(dest).Equals("."+ext,StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(dest,_file,StringComparison.OrdinalIgnoreCase))
                { MessageBox.Show(this,"请选择其他文件名，并保留 ."+ext+" 扩展名。",Text); return; }
                _saving=true;
                _range.Enabled=_reset.Enabled=_format.Enabled=_save.Enabled=_play.Enabled=false;
                _times.Text="正在导出 "+ext.ToUpperInvariant()+"…";
                double a=_range.From,b=_range.To;
                bool full = a==0 && b==_range.Duration;
                var token = _close.Token;
                try
                {
                    await Task.Run(() => Video.Export(_file,dest,a,b,full,token),token);
                    _saved=true;
                    if (!_disposed) _times.Text="已保存至  "+dest;
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { if (!_disposed) MessageBox.Show(this,ex.Message,"导出失败"); }
                finally
                {
                    _saving=false;
                    if (!_disposed) _range.Enabled=_reset.Enabled=_format.Enabled=_save.Enabled=_play.Enabled=true;
                    else Video.Remove(_file);
                }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if ((e.CloseReason==CloseReason.UserClosing || e.CloseReason==CloseReason.ApplicationExitCall) &&
                (_saving || !_saved) &&
                MessageBox.Show(this,_saving ? "停止导出并关闭录制？" : "尚未导出，放弃这段录制吗？",
                    Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
                e.Cancel=true;
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed=true;
                StopPreview();
                _close.Cancel();
                _seek.Dispose();
                _image.Dispose();
                _close.Dispose();
                if (!_saving) Video.Remove(_file);
            }
            base.Dispose(disposing);
        }
    }
}
