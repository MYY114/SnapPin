using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SnapPin
{
    // 同一条记录可双向交换。像素和图层状态一起移动，避免两组撤销栈失步。
    internal sealed class PixelHistory<T> : IDisposable
    {
        private sealed class Step
        {
            public T State;
            public PixelDelta Pixels;
        }

        private readonly List<Step> _undo = new List<Step>();
        private readonly List<Step> _redo = new List<Step>();
        private Bitmap _before;
        public bool CanUndo => _undo.Count != 0;
        public bool CanRedo => _redo.Count != 0;

        public IEnumerable<T> States
        {
            get
            {
                foreach (Step step in _undo) yield return step.State;
                foreach (Step step in _redo) yield return step.State;
            }
        }

        // 一次拖动可能有很多帧。仅在操作结束或开始下一次操作时做一次比较。
        public void Begin(Bitmap image, T state)
        {
            Commit(image);
            _before = (Bitmap)image.Clone();
            Push(new Step { State = state });
        }

        // 长图的局部笔刷可以预先确定修改范围，只需在首次触及时留存该小块。
        public void BeginLocal(Bitmap image, T state)
        {
            Commit(image);
            Push(new Step { State = state, Pixels = new PixelDelta() });
        }

        private void Push(Step step)
        {
            _undo.Add(step);
            if (_undo.Count > 12) _undo.RemoveAt(0);
            _redo.Clear();
        }

        public void Remember(Bitmap image, Rectangle area)
        {
            if (_before == null && CanUndo) _undo[_undo.Count - 1].Pixels.Remember(image, area);
        }

        public PixelDelta Commit(Bitmap image)
        {
            if (_before == null) return null;
            PixelDelta delta = PixelDelta.Compare(_before, image);
            _undo[_undo.Count - 1].Pixels = delta;
            _before.Dispose();
            _before = null;
            return delta;
        }

        public T Move(Bitmap image, T current, bool redo)
        {
            Commit(image);
            List<Step> source = redo ? _redo : _undo;
            Step step = source[source.Count - 1];
            step.Pixels.Swap(image);
            T restored = step.State;
            step.State = current;
            source.RemoveAt(source.Count - 1);
            (redo ? _undo : _redo).Add(step);
            return restored;
        }

        public void Clear()
        {
            _before?.Dispose();
            _before = null;
            _undo.Clear();
            _redo.Clear();
        }

        public void Dispose() => Clear();
    }

    internal sealed class PixelDelta
    {
        private sealed class Run
        {
            public int X, Y;
            public int[] Pixels;
        }

        private readonly List<Run> _runs = new List<Run>();
        public Rectangle Bounds { get; private set; }
        private const PixelFormat Format = PixelFormat.Format32bppArgb;

        private const int Tile = 64;
        private HashSet<Point> _saved;

        public void Remember(Bitmap image, Rectangle area)
        {
            Rectangle canvas = new Rectangle(Point.Empty, image.Size);
            area.Intersect(canvas);
            if (area.Width <= 0 || area.Height <= 0) return;
            if (_saved == null) _saved = new HashSet<Point>();
            BitmapData data = null;
            try
            {
                for (int y = area.Top / Tile * Tile; y < area.Bottom; y += Tile)
                for (int x = area.Left / Tile * Tile; x < area.Right; x += Tile)
                {
                    if (!_saved.Add(new Point(x, y))) continue;
                    if (data == null) data = image.LockBits(canvas, ImageLockMode.ReadOnly, Format);
                    var tile = Rectangle.Intersect(new Rectangle(x, y, Tile, Tile), canvas);
                    for (int r = tile.Top; r < tile.Bottom; r++)
                    {
                        var run = new Run { X = x, Y = r, Pixels = new int[tile.Width] };
                        Marshal.Copy(Address(data, run), run.Pixels, 0, tile.Width);
                        _runs.Add(run);
                    }
                    Bounds = Bounds.IsEmpty ? tile : Rectangle.Union(Bounds, tile);
                }
            }
            finally { if (data != null) image.UnlockBits(data); }
        }

        // 每次只读两行。短间隙合并成一段，避免密集纹理产生大量小对象。
        public static PixelDelta Compare(Bitmap before, Bitmap after)
        {
            if (before.Size != after.Size) throw new ArgumentException("图像尺寸已改变");
            var delta = new PixelDelta();
            var rect = new Rectangle(Point.Empty, after.Size);
            int w = rect.Width;
            var a = new int[w];
            var b = new int[w];
            BitmapData oldData = before.LockBits(rect, ImageLockMode.ReadOnly, Format);
            try
            {
                BitmapData data = after.LockBits(rect, ImageLockMode.ReadOnly, Format);
                try
                {
                    for (int y = 0; y < rect.Height; y++)
                    {
                        Marshal.Copy(IntPtr.Add(oldData.Scan0, y * oldData.Stride), a, 0, w);
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), b, 0, w);
                        int start = -1, last = -1;
                        for (int x = 0; x < w; x++)
                        {
                            if (a[x] == b[x]) continue;
                            if (start >= 0 && x - last > 32)
                            {
                                delta.Add(a, y, start, last);
                                start = -1;
                            }
                            if (start < 0) start = x;
                            last = x;
                        }
                        if (start >= 0) delta.Add(a, y, start, last);
                    }
                }
                finally { after.UnlockBits(data); }
            }
            finally { before.UnlockBits(oldData); }
            return delta;
        }

        private void Add(int[] row, int y, int start, int last)
        {
            var run = new Run { X = start, Y = y, Pixels = new int[last - start + 1] };
            Array.Copy(row, start, run.Pixels, 0, run.Pixels.Length);
            Rectangle line = new Rectangle(start, y, run.Pixels.Length, 1);
            Bounds = _runs.Count == 0 ? line : Rectangle.Union(Bounds, line);
            _runs.Add(run);
        }

        private static IntPtr Address(BitmapData data, Run run)
        {
            return IntPtr.Add(data.Scan0, run.Y * data.Stride + run.X * 4);
        }

        public void Swap(Bitmap image)
        {
            if (_runs.Count == 0) return;
            int[] temp = new int[Bounds.Width];
            var rect = new Rectangle(Point.Empty, image.Size);
            BitmapData data = image.LockBits(rect, ImageLockMode.ReadWrite, Format);
            try
            {
                foreach (Run run in _runs)
                {
                    int n = run.Pixels.Length;
                    IntPtr ptr = Address(data, run);
                    Marshal.Copy(ptr, temp, 0, n);
                    Marshal.Copy(run.Pixels, 0, ptr, n);
                    Array.Copy(temp, run.Pixels, n);
                }
            }
            finally { image.UnlockBits(data); }
        }

        // 复用撤销记录定位笔迹，未变动的像素透明。
        public Bitmap Extract(Bitmap image)
        {
            var result = new Bitmap(Bounds.Width, Bounds.Height, Format);
            try
            {
                var pixels = new int[Bounds.Width];
                var src = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, Format);
                try
                {
                    var dst = result.LockBits(new Rectangle(Point.Empty, Bounds.Size), ImageLockMode.ReadWrite, Format);
                    try
                    {
                        foreach (Run run in _runs)
                        {
                            int n = run.Pixels.Length;
                            Marshal.Copy(Address(src, run), pixels, 0, n);
                            for (int x = 0; x < n; x++)
                                pixels[x] = pixels[x] == run.Pixels[x] ? 0 :
                                    (pixels[x] | -16777216);
                            int offset = (run.Y - Bounds.Top) * dst.Stride + (run.X - Bounds.Left) * 4;
                            Marshal.Copy(pixels, 0, IntPtr.Add(dst.Scan0, offset), n);
                        }
                    }
                    finally { result.UnlockBits(dst); }
                }
                finally { image.UnlockBits(src); }
                return result;
            }
            catch { result.Dispose(); throw; }
        }
    }
}
