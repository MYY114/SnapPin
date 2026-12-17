using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SnapPin
{
    // 调用者保留输入帧。只保存新增行和边缘一帧的抽样值，完成时一次性拼图。
    internal sealed class StitchSession : IDisposable
    {
        private const int MinOverlap = 24;
        private const PixelFormat Format = PixelFormat.Format32bppArgb;
        private readonly bool _up;
        private readonly List<Bitmap> _strips = new List<Bitmap>();
        private int _width, _height, _columns, _step;
        private int[] _edge, _next, _row;
        public int Frames => _strips.Count;
        public int Height { get; private set; }

        public StitchSession(bool up) { _up = up; }

        public bool TryAdd(Bitmap frame)
        {
            if (Frames == 0)
            {
                _width = frame.Width;
                _height = frame.Height;
                _step = Math.Max(2, _width / 300);
                _columns = (_width + _step - 1) / _step;
                _edge = new int[checked(_height * _columns)];
                _next = new int[_edge.Length];
                _row = new int[_width];
                Sample(frame, _edge);
                _strips.Add(frame.Clone(new Rectangle(Point.Empty, frame.Size), Format));
                Height = _height;
                return true;
            }

            if (frame.Width != _width || frame.Height != _height || _height < MinOverlap + 4)
                return false;
            Sample(frame, _next);
            int overlap = FindOverlap();
            if (overlap == 0) return false;
            int rows = _height - overlap;
            int total = checked(Height + rows);
            _strips.Add(frame.Clone(new Rectangle(0, _up ? 0 : overlap, _width, rows), Format));
            Height = total;

            // 重叠部分以已接受的画面为准，不能直接用含光标闪烁等噪声的新帧替换。
            int keep = overlap * _columns;
            int add = rows * _columns;
            Array.Copy(_edge, _up ? 0 : add, _edge, _up ? add : 0, keep);
            int offset = _up ? 0 : keep;
            Array.Copy(_next, offset, _edge, offset, add);
            return true;
        }

        private void Sample(Bitmap frame, int[] samples)
        {
            var data = frame.LockBits(new Rectangle(Point.Empty, frame.Size), ImageLockMode.ReadOnly, Format);
            try
            {
                int i = 0;
                for (int y = 0; y < _height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, data.Stride * y), _row, 0, _width);
                    for (int x = 0; x < _width; x += _step) samples[i++] = _row[x];
                }
            }
            finally { frame.UnlockBits(data); }
        }

        private int FindOverlap()
        {
            if (Score(_height, 2.0) < 2.0) return 0;
            int max = _height - 4;
            // 精确对齐先筛一行，再核对整个重叠区。也能识别非 4 倍数的滚动距离。
            for (int k = max; k >= MinOverlap; k--)
            {
                int a = (_up ? 0 : _height - k) * _columns;
                int b = (_up ? _height - k : 0) * _columns;
                int x = 0;
                while (x < _columns && _edge[a + x] == _next[b + x]) x++;
                if (x == _columns && Score(k, 0.0) == 0.0)
                    return k < _height - 6 ? k : 0;
            }

            // 有动画或噪声时保留原有的逐 4 行粗搜、逐行精修和 RGB 平均差阈值。
            int best = 0;
            double diff = double.MaxValue;
            for (int k = max; k >= MinOverlap; k -= 4)
            {
                double score = Score(k, diff);
                if (score < diff) { diff = score; best = k; }
                if (diff < 0.8) break;
            }
            int end = Math.Min(max, best + 4);
            for (int k = Math.Max(MinOverlap, best - 4); k <= end; k++)
            {
                if (k == best) continue;
                double score = Score(k, diff);
                if (score < diff) { diff = score; best = k; }
            }
            // 非整步滚动且夹有光标等小范围变化时，粗搜可能完全跳过正确位置。
            // 仅在粗搜失败时补查，差异超出小阈值就结束该候选的比较。
            if (diff > 26.0)
            {
                for (int k = max; k >= MinOverlap; k--)
                {
                    if ((max - k) % 4 == 0) continue;
                    double score = Score(k, Math.Min(diff, 2.0));
                    if (score < diff) { diff = score; best = k; }
                    if (diff < 0.8) break;
                }
            }
            return best < _height - 6 && diff <= 26.0 ? best : 0;
        }

        private double Score(int rows, double best)
        {
            int step = Math.Max(2, rows / 300);
            long channels = (long)((rows + step - 1) / step) * _columns * 3;
            double limit = best * channels;
            int a = _up ? 0 : _height - rows;
            int b = _up ? _height - rows : 0;
            long sum = 0;
            for (int y = 0; y < rows; y += step)
            {
                int i = (a + y) * _columns;
                int j = (b + y) * _columns;
                for (int x = 0; x < _columns; x++)
                {
                    int p = _edge[i++], q = _next[j++];
                    if (p == q) continue;
                    sum += Math.Abs((p & 255) - (q & 255));
                    sum += Math.Abs(((p >> 8) & 255) - ((q >> 8) & 255));
                    sum += Math.Abs(((p >> 16) & 255) - ((q >> 16) & 255));
                }
                if (sum > limit) return double.MaxValue;
            }
            return (double)sum / channels;
        }

        public Bitmap Finish()
        {
            if (Frames == 0) return null;
            if (Frames == 1)
            {
                Bitmap single = _strips[0];
                _strips.Clear();
                return single;
            }

            var result = new Bitmap(_width, Height, Format);
            try
            {
                using (var g = Graphics.FromImage(result))
                {
                    g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    int y = 0;
                    for (int i = 0; i < Frames; i++)
                    {
                        Bitmap strip = _strips[_up ? Frames - 1 - i : i];
                        g.DrawImageUnscaled(strip, 0, y);
                        y += strip.Height;
                        strip.Dispose();
                    }
                }
                _strips.Clear();
                return result;
            }
            catch { result.Dispose(); throw; }
        }

        public void Dispose()
        {
            foreach (Bitmap strip in _strips) strip.Dispose();
            _strips.Clear();
        }
    }
}
