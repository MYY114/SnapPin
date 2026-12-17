using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SnapPin
{
    internal static class Video
    {
        internal static string Encoder => Path.Combine(Path.GetDirectoryName(typeof(Video).Assembly.Location), "tools", "ffmpeg.exe");
        internal const string H264 = " -c:v libx264 -threads 2 -preset ultrafast -tune zerolatency -crf 18 -pix_fmt yuv420p ";
        internal static string Seconds(double n) => n.ToString("0.000", CultureInfo.InvariantCulture);
        private static readonly char[] InvalidChars = { '"','\r','\n' };
        internal static string Quote(string s)
        {
            if (s.IndexOfAny(InvalidChars) >= 0) throw new ArgumentException("文件或设备名称无效");
            return "\"" + s + "\"";
        }

        internal static Process Spawn(string args, bool input = false, bool output = false)
        {
            if (!File.Exists(Encoder)) throw new FileNotFoundException("找不到 tools\\ffmpeg.exe，请完整解压绿色版。");
            var info = new ProcessStartInfo(Encoder, "-hide_banner -loglevel error -nostats -filter_threads 1 -filter_complex_threads 1 " + args)
            {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardInput = input,
                RedirectStandardOutput = output, RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8
            };
            return Process.Start(info);
        }

        internal static void Kill(Process p)
        {
            try { if (!p.HasExited) p.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        internal static string Run(string args, CancellationToken cancel, bool listing = false)
        {
            cancel.ThrowIfCancellationRequested();
            using (var p = Spawn("-nostdin " + args))
            using (cancel.Register(() => Kill(p)))
            {
                string error = p.StandardError.ReadToEnd();
                p.WaitForExit();
                cancel.ThrowIfCancellationRequested();
                if (p.ExitCode != 0 && !listing) throw new IOException("视频处理失败。\n" + error.Trim());
                return error;
            }
        }

        internal static List<string> Cameras(CancellationToken token)
        {
            var list = new List<string>();
            string output = Run("-loglevel info -list_devices true -f dshow -i dummy", token, true);
            foreach (Match m in Regex.Matches(output, "\"([^\"]+)\" \\(video\\)"))
                list.Add(m.Groups[1].Value);
            return list;
        }

        internal static void Export(string file, string destination, double from, double to, bool full, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (from < 0 || to <= from) throw new ArgumentOutOfRangeException(nameof(from));
            bool gif = Path.GetExtension(destination).Equals(".gif", StringComparison.OrdinalIgnoreCase);
            string part = Path.Combine(Path.GetDirectoryName(destination), "SnapPin-" + Guid.NewGuid().ToString("N") + (gif ? ".gif" : ".mp4"));
            try
            {
                if (full && !gif)
                {
                    using (var src = File.OpenRead(file))
                    using (var dest = new FileStream(part,FileMode.CreateNew,FileAccess.Write))
                    {
                        var buffer = new byte[81920];
                        int n;
                        while ((n = src.Read(buffer,0,buffer.Length)) > 0)
                        {
                            token.ThrowIfCancellationRequested();
                            dest.Write(buffer,0,n);
                        }
                    }
                }
                else
                {
                    string args = "-threads 2 -ss " + Seconds(from) + " -i " + Quote(file) + " -t " + Seconds(to-from) + " -an ";
                    // 逐帧调色板，避免把整段视频缓存到内存。
                    args += gif ? "-filter_complex \"[0:v]trim=duration=" + Seconds(to-from) +
                        ",fps=12:round=up,scale=w='min(iw,960)':h='min(ih,960)':force_original_aspect_ratio=decrease:flags=bicubic,split[a][b];" +
                        "[a]palettegen=stats_mode=single:max_colors=192[p];[b][p]paletteuse=new=1:dither=bayer\" -loop 0 "
                        : H264 + "-movflags +faststart ";
                    Run(args + "-n " + Quote(part),token);
                }
                token.ThrowIfCancellationRequested();
                if (new FileInfo(part).Length < 20) throw new IOException("没有可导出的画面。");
                if (File.Exists(destination)) File.Replace(part,destination,null);
                else File.Move(part,destination);
            }
            finally { Remove(part); }
        }

        internal static void Remove(string path)
        {
            try { if (path != null) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal sealed class Recording
    {
        public readonly Rectangle Area;
        public readonly int Fps;
        public readonly string FilePath;
        public bool Pointer, Hints;
        public string Camera;
        public volatile bool Paused, Stopping;
        public volatile int Frames;
        public double Duration => Frames / (double)Fps;

        public Recording(Rectangle area, int fps)
        {
            Area = area;
            Fps = fps;
            FilePath = Path.Combine(Path.GetTempPath(), "SnapPin-" + Guid.NewGuid().ToString("N") + ".mp4");
        }

        // ScreenCapture 写入同一块像素内存，管道产生背压时不会排队堆积 Bitmap。
        public void Encode(CancellationToken cancel, Action<Bitmap,int> sample = null)
        {
            int w = Area.Width, h = Area.Height;
            string args = "-threads 1 -f rawvideo -pixel_format bgra -video_size " + w + "x" + h +
                " -framerate " + Fps + " -i pipe:0 ";
            if (!string.IsNullOrEmpty(Camera))
            {
                int side = Math.Max(32, Math.Min(240, Math.Min(h/3, w/4))) & ~1;
                args += "-thread_queue_size 2 -f dshow -i " + Video.Quote("video=" + Camera) +
                    " -filter_complex \"[1:v]setpts=PTS-STARTPTS,scale=" + side + ":-2[cam];[0:v][cam]overlay=W-w-10:H-h-10:shortest=1,pad=ceil(iw/2)*2:ceil(ih/2)*2\" ";
            }
            else args += "-vf pad=ceil(iw/2)*2:ceil(ih/2)*2 ";
            args += "-an " + Video.H264 + "-n " + Video.Quote(FilePath);
            using (var p = Video.Spawn(args, true))
            using (cancel.Register(() => Video.Kill(p)))
            {
                Task<string> error = p.StandardError.ReadToEndAsync();
                try
                {
                    int size = checked(w*h*4);
                    // 将同一块非托管内存用作位图和管道输入。录制结束立即释放，不等待大对象堆回收。
                    IntPtr buffer = Marshal.AllocHGlobal(size);
                    try
                    {
                        using (var frame = new Bitmap(w,h,w*4,PixelFormat.Format32bppArgb,buffer))
                        using (var pen = new Pen(Color.FromArgb(230,255,74,56),3))
                        using (var font = new Font("Segoe UI",13f,FontStyle.Bold))
                        using (var background = new SolidBrush(Color.FromArgb(210,22,30,48)))
                        {
                            var clock = Stopwatch.StartNew();
                            using (var g = Graphics.FromImage(frame)) g.Clear(Color.Black);
                            var pipe = ((FileStream)p.StandardInput.BaseStream).SafeFileHandle;
                            while (!Stopping || Frames == 0)
                            {
                                cancel.ThrowIfCancellationRequested();
                                if (p.HasExited) throw new IOException("编码器已退出");
                                if (Paused && !Stopping) { clock.Stop(); Thread.Sleep(30); continue; }
                                clock.Start();
                                int wait = (int)(1000L*Frames/Fps - clock.ElapsedMilliseconds);
                                if (wait > 0) { Thread.Sleep(Math.Min(15,wait)); continue; }
                                if (sample != null) sample(frame,Frames);
                                else
                                {
                                    ScreenCapture.CopyTo(frame,Area.Location,Pointer);
                                    if (Hints) DrawHints(frame,pen,font,background);
                                }
                                if (!WriteFile(pipe,buffer,size,out int written,IntPtr.Zero))
                                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                                if (written != size) throw new IOException("视频帧写入不完整。");
                                Frames++;
                                if (Frames == 1) clock.Restart();
                            }
                        }
                    }
                    finally { Marshal.FreeHGlobal(buffer); }
                    p.StandardInput.Close();
                    if (!p.WaitForExit(15000)) throw new TimeoutException("编码器结束超时");
                    if (p.ExitCode != 0) throw new IOException("视频编码失败");
                }
                catch (Exception ex)
                {
                    Video.Kill(p);
                    cancel.ThrowIfCancellationRequested();
                    string message = error.Wait(1500) ? error.Result.Trim() : "";
                    throw new IOException(message.Length == 0 ? ex.Message : message, ex);
                }
            }
        }

        [DllImport("kernel32.dll",SetLastError=true)]
        private static extern bool WriteFile(Microsoft.Win32.SafeHandles.SafeFileHandle pipe,
            IntPtr data, int count, out int written, IntPtr overlapped);

        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        private static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;
        private int _mouseUntil, _keysUntil;
        private Point _click;
        private string _shortcut;
        private void DrawHints(Bitmap image, Pen pen, Font font, Brush background)
        {
            using (var g = Graphics.FromImage(image))
            {
                if (Down(1) || Down(2))
                {
                    _click = System.Windows.Forms.Cursor.Position;
                    _mouseUntil = Frames + Math.Max(2,Fps/5);
                }
                if (Frames < _mouseUntil)
                    g.DrawEllipse(pen,_click.X-Area.Left-14,_click.Y-Area.Top-14,28,28);
                // 只显示组合键，不采集普通输入，不保存按键记录。
                string label = (Down(17) ? "Ctrl + " : "") + (Down(18) ? "Alt + " : "") + (Down(16) ? "Shift + " : "");
                if (Down(17) || Down(18))
                    for (int key = 65; key <= 90; key++)
                        if (Down(key)) { label += (char)key; break; }
                label = label.TrimEnd(' ','+');
                if (label.Length > 0 && (Frames >= _keysUntil || _shortcut == null ||
                    label.Length >= _shortcut.Length || !_shortcut.StartsWith(label,StringComparison.Ordinal)))
                {
                    _shortcut = label;
                    _keysUntil = Frames + Fps/2;
                }
                if (Frames >= _keysUntil) return;
                label = _shortcut;
                int width = (int)g.MeasureString(label,font).Width + 22;
                int x = (image.Width-width)/2, y = image.Height-50;
                g.FillRectangle(background,x,y,width,34);
                g.DrawString(label,font,Brushes.White,x+11,y+5);
            }
        }
    }
}
