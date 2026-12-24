using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace SnapPin
{
    internal sealed class OcrWord
    {
        public string Text;
        public RectangleF Box;
        public int Line;
    }

    internal sealed class OcrResult : List<OcrWord>
    {
        internal string Engine;
        internal bool Fallback;
        internal bool Neural => Engine == "pp-ocr-v4";
    }

    internal static class LocalOcr
    {
        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1);
        internal static string Executable => typeof(LocalOcr).Assembly.Location;
        private static string Worker => Path.Combine(Path.GetDirectoryName(Executable), "tools", "ocr", "SnapPin.Ocr.exe");
        internal static bool HasModel => Environment.Is64BitOperatingSystem && File.Exists(Worker);

        internal static void RunWorker()
        {
            try
            {
                using (var input = new BinaryReader(Console.OpenStandardInput()))
                using (var output = new BinaryWriter(Console.OpenStandardOutput()))
                    Recognize(input, output);
            }
            catch (Exception ex)
            {
                using (var error = new StreamWriter(Console.OpenStandardError(), new System.Text.UTF8Encoding(false)))
                    error.WriteLine(ex.Message);
                Environment.ExitCode = 1;
            }
        }

        private static void Recognize(BinaryReader input, BinaryWriter output)
        {
            string code = input.ReadString();
            var engine = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language(code));
            if (engine == null && code == "zh-Hans-CN")
                engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null) throw new InvalidOperationException("请在 Windows 语言设置中安装对应的 OCR 语言包。");
            output.Write(engine.RecognizerLanguage.LanguageTag);
            output.Flush();
            byte[] pixels = null;
            for (;;)
            {
                int w = input.ReadInt32();
                if (w == 0) return;
                int h = input.ReadInt32();
                if (w < 1 || h < 1 || w > 4096 || h > 4096) throw new InvalidDataException();
                if (pixels == null || pixels.Length != w * 4) pixels = new byte[w * 4];
                using (var writer = new DataWriter())
                {
                    for (int y = 0; y < h; y++)
                    {
                        int read = 0;
                        while (read < pixels.Length)
                        {
                            int n = input.Read(pixels, read, pixels.Length - read);
                            if (n == 0) throw new EndOfStreamException();
                            read += n;
                        }
                        writer.WriteBytes(pixels);
                    }
                    using (var bitmap = SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),
                        BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Ignore))
                    using (var done = new ManualResetEventSlim())
                    {
                        var op = engine.RecognizeAsync(bitmap);
                        op.Completed = (a, b) => done.Set();
                        done.Wait();
                        var result = op.GetResults();
                        output.Write(result.Lines.Count);
                        foreach (var line in result.Lines)
                        {
                            output.Write(line.Words.Count);
                            foreach (var word in line.Words)
                            {
                                var b = word.BoundingRect;
                                output.Write(word.Text);
                                output.Write((float)b.X);
                                output.Write((float)b.Y);
                                output.Write((float)b.Width);
                                output.Write((float)b.Height);
                            }
                        }
                        output.Flush();
                    }
                }
            }
        }

        // 调用者交出图像所有权。按块处理长图，重叠区按行中心归属，模型随进程退出释放。
        public static async Task<List<OcrWord>> ReadAsync(Bitmap owned, string language, CancellationToken token)
        {
            using (owned)
            {
                await Gate.WaitAsync(token).ConfigureAwait(false);
                try { return await Task.Run(() => Read(owned, language, token), token).ConfigureAwait(false); }
                finally { Gate.Release(); }
            }
        }

        private static List<OcrWord> Read(Bitmap source, string language, CancellationToken token)
        {
            if (language == "ppocr")
                return Run(source, "zh-Hans-CN", Worker, token);
            bool auto = language == "zh-Hans-CN" && HasModel;
            if (auto)
            {
                try { return Run(source, language, Worker, token); }
                catch (Exception ex) when (ex is InvalidOperationException || ex is IOException ||
                    ex is System.ComponentModel.Win32Exception || ex is TimeoutException)
                {
                    token.ThrowIfCancellationRequested();
                }
            }
            var result = Run(source, language == "system" ? "zh-Hans-CN" : language, Executable, token);
            result.Fallback = auto;
            return result;
        }

        private static OcrResult Run(Bitmap source, string language, string program, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            OcrResult words;
            using (var p = Process.Start(new ProcessStartInfo(program, "--ocr-worker")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true, StandardErrorEncoding = System.Text.Encoding.UTF8
            }))
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            using (timeout.Token.Register(() => Video.Kill(p)))
            {
                var error = p.StandardError.ReadToEndAsync();
                try
                {
                    timeout.CancelAfter(45000);
                    using (var send = new BinaryWriter(p.StandardInput.BaseStream))
                    using (var receive = new BinaryReader(p.StandardOutput.BaseStream))
                    {
                        send.Write(language);
                        send.Flush();
                        string tag = receive.ReadString();
                        double scale = tag == "pp-ocr-v4" ? Math.Min(1d,4096d/source.Width) :
                            Math.Min(source.Width <= 540 && source.Height <= 300 ? 1.5d : 1d, 2560d / source.Width);
                        words = ReadTiles(source, scale, tag, timeout, send, receive, token);
                        if (tag.StartsWith("zh", StringComparison.OrdinalIgnoreCase) &&
                            (long)source.Width * source.Height <= 2000000 && source.Height <= 1400)
                            RecheckSplits(words, () => ReadTiles(source, 0.75, tag, timeout, send, receive, token));
                        send.Write(0);
                        send.Flush();
                    }
                    return words;
                }
                catch (IOException)
                {
                    token.ThrowIfCancellationRequested();
                    if (timeout.IsCancellationRequested) throw new TimeoutException("本地识别超时，请缩小选区后重试。");
                    string message = p.WaitForExit(1500) ? error.Result.Trim() : "";
                    throw new InvalidOperationException(message.Length == 0 ? "识别失败，请检查 Windows OCR 语言包。" : message);
                }
                finally
                {
                    if (!p.WaitForExit(1500)) Video.Kill(p);
                }
            }
        }

        // 左右偏旁有时被分别识别。只复查同一行、合起来接近方形的两个窄汉字。
        // 第二次结果必须在同一位置识别出一个完整汉字，其他文字和框保持原样。
        private static void RecheckSplits(List<OcrWord> words, Func<List<OcrWord>> retry)
        {
            List<OcrWord> second = null;
            for (int i = words.Count-2; i >= 0; i--)
            {
                OcrWord left = words[i], right = words[i+1];
                if (left.Line != right.Line || !IsHan(left) || !IsHan(right)) continue;
                RectangleF pair = RectangleF.Union(left.Box,right.Box);
                if (pair.Height < 28 || pair.Width < pair.Height * 0.72f || pair.Width > pair.Height * 1.16f ||
                    left.Box.Width > pair.Height * 0.68f || right.Box.Width > pair.Height * 0.68f ||
                    Math.Abs(left.Box.Top-right.Box.Top) > pair.Height * 0.25f) continue;
                if (second == null) second = retry();
                foreach (var match in second)
                {
                    if (!IsHan(match)) continue;
                    var common = RectangleF.Intersect(pair,match.Box);
                    float area = common.Width * common.Height;
                    if (area < 0.8f * Math.Max(pair.Width * pair.Height,match.Box.Width * match.Box.Height)) continue;
                    left.Text = match.Text;
                    left.Box = pair;
                    words.RemoveAt(i+1);
                    break;
                }
            }
        }

        private static bool IsHan(OcrWord word) =>
            word.Text.Length == 1 && word.Text[0] >= 0x4e00 && word.Text[0] <= 0x9fff;

        private static OcrResult ReadTiles(Bitmap source, double scale, string tag, CancellationTokenSource timeout,
            BinaryWriter send, BinaryReader receive, CancellationToken token)
        {
            var words = new OcrResult { Engine = tag };
            int lineNo = 0;
            int maxHeight = words.Neural ? Math.Min(1400, 4400000 / Math.Min(4096,source.Width) - 160) : 1400;
            int rowStep = (int)(maxHeight / scale);
            for (int start = 0; start < source.Height; start += rowStep)
            {
                token.ThrowIfCancellationRequested();
                timeout.CancelAfter(45000);
                int top = Math.Max(0, start - 80);
                int bottom = Math.Min(source.Height, start + rowStep + 80);
                int w = Math.Max(1, (int)Math.Round(source.Width * scale));
                int h = Math.Max(1, (int)Math.Round((bottom - top) * scale));
                // 常规截图直接按行读取，只有缩放时才分配临时画布。
                using (var tile = scale == 1 ? null : new Bitmap(w, h, PixelFormat.Format32bppArgb))
                {
                    if (tile != null)
                    using (var g = Graphics.FromImage(tile))
                    {
                        g.Clear(Color.White);
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(source, new Rectangle(0, 0, w, h), 0, top, source.Width, bottom - top, GraphicsUnit.Pixel);
                    }
                    send.Write(w);
                    send.Write(h);
                    byte[] row = new byte[w * 4];
                    var image = tile ?? source;
                    var data = image.LockBits(new Rectangle(0, tile == null ? top : 0, w, h),
                        ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    try
                    {
                        for (int y = 0; y < h; y++)
                        {
                            Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                            send.Write(row);
                        }
                        send.Flush();
                    }
                    finally { image.UnlockBits(data); }
                }
                int lines = receive.ReadInt32();
                float ratioX = source.Width / (float)w;
                float ratioY = (bottom - top) / (float)h;
                for (int i = 0; i < lines; i++)
                {
                    // An active long page may legitimately take longer than one timeout.
                    if (words.Neural) timeout.CancelAfter(45000);
                    int count = receive.ReadInt32();
                    bool keep = false;
                    for (int j = 0; j < count; j++)
                    {
                        string value = receive.ReadString();
                        var box = new RectangleF(receive.ReadSingle() * ratioX, top + receive.ReadSingle() * ratioY,
                            receive.ReadSingle() * ratioX, receive.ReadSingle() * ratioY);
                        if (j == 0) keep = box.Top + box.Height / 2 >= start && box.Top + box.Height / 2 < start + rowStep;
                        if (keep) words.Add(new OcrWord { Text = value, Line = lineNo, Box = box });
                    }
                    if (keep) lineNo++;
                }
            }
            return words;
        }
    }
}
