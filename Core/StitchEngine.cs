using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SnapPin
{
    /// <summary>滚动长截图的重叠行匹配与拼接。</summary>
    internal static class StitchEngine
    {
        public sealed class MatchResult
        {
            public bool HasNewContent;
            public bool SameAsPrevious;
            public int Overlap;
            public double Diff;
        }

        private const int MinOverlap = 24;

        public static MatchResult Analyze(Bitmap accumulated, Bitmap frame)
        {
            MatchResult result = new MatchResult();
            if (accumulated == null || frame == null) return result;
            if (accumulated.Width != frame.Width) return result;

            int w = frame.Width;
            int h = frame.Height;
            int accH = accumulated.Height;
            if (h < MinOverlap + 4 || accH < h) return result;

            int strideAcc;
            byte[] acc = ToBytes(accumulated, out strideAcc);
            int strideFrm;
            byte[] frm = ToBytes(frame, out strideFrm);

            // 先判断画面是否压根没动：整帧与累积图底部完全一致
            double same = Score(acc, strideAcc, accH - h, frm, strideFrm, 0, h, w, 8);
            if (same < 2.0)
            {
                result.SameAsPrevious = true;
                result.Diff = same;
                result.Overlap = h;
                return result;
            }

            int bestK = -1;
            double bestDiff = double.MaxValue;

            int maxK = Math.Min(h - 4, accH);
            for (int k = maxK; k >= MinOverlap; k -= 4)
            {
                double d = Score(acc, strideAcc, accH - k, frm, strideFrm, 0, k, w, 6);
                if (d < bestDiff)
                {
                    bestDiff = d;
                    bestK = k;
                }
                if (bestDiff < 0.8) break;
            }

            // 在最佳附近做 1 行精修
            if (bestK > 0)
            {
                for (int k = Math.Max(MinOverlap, bestK - 4); k <= Math.Min(maxK, bestK + 4); k++)
                {
                    if (k == bestK) continue;
                    double d = Score(acc, strideAcc, accH - k, frm, strideFrm, 0, k, w, 2);
                    if (d < bestDiff)
                    {
                        bestDiff = d;
                        bestK = k;
                    }
                }
            }

            result.Overlap = bestK;
            result.Diff = bestDiff;
            result.HasNewContent = bestK > 0 && bestK < h - 6 && bestDiff <= 26.0;
            return result;
        }

        /// <summary>
        /// 向上滚动时，新帧的底部与累积图的顶部重叠；新内容出现在帧的上方。
        /// </summary>
        public static MatchResult AnalyzeUp(Bitmap accumulated, Bitmap frame)
        {
            MatchResult result = new MatchResult();
            if (accumulated == null || frame == null) return result;
            if (accumulated.Width != frame.Width) return result;

            int w = frame.Width;
            int h = frame.Height;
            int accH = accumulated.Height;
            if (h < MinOverlap + 4 || accH < h) return result;

            int strideAcc;
            byte[] acc = ToBytes(accumulated, out strideAcc);
            int strideFrm;
            byte[] frm = ToBytes(frame, out strideFrm);

            // 画面没有移动：累积图顶部与当前整帧一致。
            double same = Score(acc, strideAcc, 0, frm, strideFrm, 0, h, w, 8);
            if (same < 2.0)
            {
                result.SameAsPrevious = true;
                result.Diff = same;
                result.Overlap = h;
                return result;
            }

            int bestK = -1;
            double bestDiff = double.MaxValue;

            int maxK = Math.Min(h - 4, accH);
            for (int k = maxK; k >= MinOverlap; k -= 4)
            {
                double d = Score(acc, strideAcc, 0, frm, strideFrm, h - k, k, w, 6);
                if (d < bestDiff)
                {
                    bestDiff = d;
                    bestK = k;
                }
                if (bestDiff < 0.8) break;
            }

            if (bestK > 0)
            {
                for (int k = Math.Max(MinOverlap, bestK - 4); k <= Math.Min(maxK, bestK + 4); k++)
                {
                    if (k == bestK) continue;
                    double d = Score(acc, strideAcc, 0, frm, strideFrm, h - k, k, w, 2);
                    if (d < bestDiff)
                    {
                        bestDiff = d;
                        bestK = k;
                    }
                }
            }

            result.Overlap = bestK;
            result.Diff = bestDiff;
            result.HasNewContent = bestK > 0 && bestK < h - 6 && bestDiff <= 26.0;
            return result;
        }

        /// <summary>把新帧接到累积图下方，返回新的位图（调用方负责释放旧的）。</summary>
        public static Bitmap Append(Bitmap accumulated, Bitmap frame, int overlap)
        {
            if (overlap < 0) overlap = 0;
            int add = frame.Height - overlap;
            if (add <= 0) return (Bitmap)accumulated.Clone();

            Bitmap merged = new Bitmap(accumulated.Width, accumulated.Height + add, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(merged))
            {
                g.DrawImageUnscaled(accumulated, 0, 0);
                Rectangle src = new Rectangle(0, overlap, frame.Width, add);
                g.DrawImage(frame, new Rectangle(0, accumulated.Height, frame.Width, add),
                    src, GraphicsUnit.Pixel);
            }
            return merged;
        }

        /// <summary>把新帧接到累积图上方，返回新的位图（调用方负责释放旧的）。</summary>
        public static Bitmap AppendUp(Bitmap accumulated, Bitmap frame, int overlap)
        {
            if (overlap < 0) overlap = 0;
            int add = frame.Height - overlap;
            if (add <= 0) return (Bitmap)accumulated.Clone();

            Bitmap merged = new Bitmap(accumulated.Width, accumulated.Height + add, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(merged))
            {
                Rectangle src = new Rectangle(0, 0, frame.Width, add);
                g.DrawImage(frame, new Rectangle(0, 0, frame.Width, add), src, GraphicsUnit.Pixel);
                g.DrawImageUnscaled(accumulated, 0, add);
            }
            return merged;
        }

        private static byte[] ToBytes(Bitmap bmp, out int stride)
        {
            Rectangle rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            byte[] buffer;

            using (Bitmap clone = new Bitmap(bmp.Width, bmp.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(clone))
                {
                    g.DrawImage(bmp, rect);
                }

                BitmapData data = clone.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    stride = data.Stride;
                    buffer = new byte[stride * bmp.Height];
                    Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
                }
                finally
                {
                    clone.UnlockBits(data);
                }
            }
            return buffer;
        }

        /// <summary>比较 a 从 aStartRow 起、b 从 bStartRow 起，共 rows 行，逐通道平均绝对差。</summary>
        private static double Score(byte[] a, int strideA, int aStartRow,
                                    byte[] b, int strideB, int bStartRow,
                                    int rows, int width, int sampleRows)
        {
            if (aStartRow < 0 || bStartRow < 0) return double.MaxValue;

            // 尽量覆盖整块重叠区，避免只抽到空白行导致错误匹配。
            int rowStep = Math.Max(2, rows / 300);
            int colStep = Math.Max(8, (width / 300) * 4);

            long sum = 0;
            long count = 0;

            for (int r = 0; r < rows; r += rowStep)
            {
                int ia = (aStartRow + r) * strideA;
                int ib = (bStartRow + r) * strideB;
                for (int c = 0; c < width * 4; c += colStep)
                {
                    int pa = ia + c;
                    int pb = ib + c;
                    if (pa + 2 >= a.Length || pb + 2 >= b.Length) break;

                    sum += Math.Abs(a[pa] - b[pb]);
                    sum += Math.Abs(a[pa + 1] - b[pb + 1]);
                    sum += Math.Abs(a[pa + 2] - b[pb + 2]);
                    count += 3;
                }
            }

            if (count == 0) return double.MaxValue;
            return (double)sum / count;
        }
    }
}
