using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace SnapPin
{
    internal sealed partial class PinForm
    {
        private List<OcrWord> _words;
        private CancellationTokenSource _scan;
        private int _startWord = -1, _endWord = -1;
        private bool _selecting;
        private ToolStripDropDown _selectionMenu;
        private readonly List<Tuple<Rectangle, Bitmap>> _marks = new List<Tuple<Rectangle, Bitmap>>();

        protected override async void OnMouseHover(EventArgs e)
        {
            base.OnMouseHover(e);
            if (_words != null || _scan != null || _dragging || _resizing || _clickThrough ||
                (long)_bmp.Width * _bmp.Height > 6000000) return;
            var cancel = _scan = new CancellationTokenSource();
            try
            {
                Cursor = Cursors.AppStarting;
                var result = await LocalOcr.ReadAsync((Bitmap)_bmp.Clone(), "zh-Hans-CN", cancel.Token);
                if (_scan == cancel)
                {
                    _words = result;
                    Cursor = WordAt(PointToClient(MousePosition)) < 0 ? Cursors.Default : Cursors.IBeam;
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception) { if (_scan == cancel) _words = new List<OcrWord>(); }
            finally
            {
                if (_scan == cancel)
                {
                    _scan = null;
                    if (Cursor == Cursors.AppStarting) Cursor = Cursors.Default;
                }
                cancel.Dispose();
            }
        }

        private void ReadPin()
        {
            CancelScan();
            _words = OcrForm.Open(this, _bmp, _words) ?? _words;
            ClearSelection();
        }

        private void CancelScan()
        {
            var current = _scan;
            _scan = null;
            current?.Cancel();
            Cursor = Cursors.Default;
        }

        private void ResetPinText()
        {
            CancelScan();
            _words = null;
            ClearSelection();
            foreach (var entry in _marks) entry.Item2.Dispose();
            _marks.Clear();
        }

        private int WordAt(Point client)
        {
            if (_words == null || _words.Count == 0) return -1;
            float x = (client.X - 1) * _bmp.Width / (float)Math.Max(1, Width - 2);
            float y = (client.Y - 1) * _bmp.Height / (float)Math.Max(1, Height - 2);
            int nearest = -1;
            double distance = double.MaxValue;
            for (int i = 0; i < _words.Count; i++)
            {
                var r = _words[i].Box;
                if (r.Contains(x,y)) return i;
                if (!_selecting && (x < r.Left-2 || x > r.Right+2 || y < r.Top-2 || y > r.Bottom+2)) continue;
                double d = Math.Abs(y - (r.Top + r.Height / 2)) * 5 +
                    Math.Max(0, Math.Max(r.Left - x, x - r.Right));
                if (d < distance) { distance = d; nearest = i; }
            }
            return nearest;
        }

        private void ClearSelection()
        {
            _startWord = _endWord = -1;
            _selecting = false;
            Invalidate();
        }

        private int First => Math.Min(_startWord, _endWord);
        private int Last => Math.Max(_startWord, _endWord);

        private IEnumerable<RectangleF> SelectedLines()
        {
            if (First < 0 || _words == null) yield break;
            int i = First;
            while (i <= Last)
            {
                int line = _words[i].Line;
                var area = _words[i++].Box;
                while (i <= Last && _words[i].Line == line)
                    area = RectangleF.Union(area, _words[i++].Box);
                yield return area;
            }
        }

        private void PaintSelection(Graphics g)
        {
            if (First < 0) return;
            float sx = (Width - 2f) / _bmp.Width, sy = (Height - 2f) / _bmp.Height;
            using (var brush = new SolidBrush(Color.FromArgb(85, UiTheme.Accent)))
                foreach (var r in SelectedLines()) g.FillRectangle(brush, 1+r.X*sx, 1+r.Y*sy, r.Width*sx, r.Height*sy);
        }

        private void CopyWords()
        {
            if (First < 0) return;
            try { Clipboard.SetText(OcrForm.Join(_words, First, Last)); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "复制失败"); }
        }

        private ToolStripDropDown WordMenu()
        {
            if (_selectionMenu == null)
            {
                _selectionMenu = new ToolStripDropDown {
                    AutoSize = true, Padding = new Padding(4), BackColor = Color.White, ForeColor = UiTheme.Ink,
                    Font = new Font("Microsoft YaHei UI",9f), LayoutStyle = ToolStripLayoutStyle.HorizontalStackWithOverflow,
                    RenderMode = ToolStripRenderMode.System
                };
                _selectionMenu.KeyDown += (sender, args) =>
                {
                    if (args.KeyData == (Keys.Control | Keys.C)) CopyWords();
                    else if (args.KeyData == Keys.Escape) ClearSelection();
                    else return;
                    args.SuppressKeyPress = true;
                    _selectionMenu.Close();
                };
                foreach (string label in new[] { "复制", "高亮", "波浪线", "下划线", "删除线", "×" })
                {
                    var button = new ToolStripButton(label) {
                        DisplayStyle = ToolStripItemDisplayStyle.Text, Padding = new Padding(5,3,5,3),
                        ForeColor = label == "复制" ? UiTheme.Accent : UiTheme.Ink,
                        ToolTipText = label == "×" ? "取消选择" : label
                    };
                    button.Click += delegate
                    {
                        _selectionMenu.Close();
                        if (label == "复制") CopyWords();
                        else if (label == "×") ClearSelection();
                        else Mark(label);
                    };
                    _selectionMenu.Items.Add(button);
                }
            }
            return _selectionMenu;
        }

        private void ShowWordMenu(Point p)
        {
            var menu = WordMenu();
            Size size = menu.GetPreferredSize(Size.Empty);
            var screen = PointToScreen(p);
            var wa = Screen.FromPoint(screen).WorkingArea;
            int left = Math.Max(wa.Left,Math.Min(wa.Right-size.Width,screen.X-size.Width/2));
            int top = screen.Y+19+size.Height <= wa.Bottom ? screen.Y+19 : screen.Y-size.Height-24;
            menu.Show(new Point(left,Math.Max(top,wa.Top)));
        }

        private void Mark(string style)
        {
            if (First < 0) return;
            Rectangle bounds = Rectangle.Empty;
            foreach (var line in SelectedLines())
            {
                var r = Rectangle.Ceiling(line);
                bounds = bounds.IsEmpty ? r : Rectangle.Union(bounds,r);
            }
            bounds.Inflate(4,6);
            bounds.Intersect(new Rectangle(Point.Empty,_bmp.Size));
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            long pixels = (long)bounds.Width * bounds.Height;
            foreach (var entry in _marks) pixels += (long)entry.Item1.Width * entry.Item1.Height;
            if ((long)bounds.Width * bounds.Height > 6000000)
            {
                MessageBox.Show(this, "选中文字的范围过大，请分段标记。", "SnapPin");
                return;
            }
            while (_marks.Count > 0 && (_marks.Count >= 12 || pixels > 6000000))
            {
                var oldest = _marks[0];
                pixels -= (long)oldest.Item1.Width * oldest.Item1.Height;
                oldest.Item2.Dispose();
                _marks.RemoveAt(0);
            }
            _marks.Add(Tuple.Create(bounds,_bmp.Clone(bounds,_bmp.PixelFormat)));
            using (var g = Graphics.FromImage(_bmp))
            using (var brush = new SolidBrush(Color.FromArgb(100,255,207,28)))
            using (var pen = new Pen(Color.FromArgb(234,63,63),2))
            {
                g.SetClip(bounds);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                foreach (var r in SelectedLines())
                {
                    float y = style == "删除线" ? r.Top+r.Height/2 : r.Bottom+1;
                    if (style == "高亮") g.FillRectangle(brush,r);
                    else if (style == "波浪线")
                    {
                        using (var path = new GraphicsPath())
                        {
                            for (float x = r.Left; x < r.Right; x += 8)
                            {
                                float step = Math.Min(8, r.Right-x);
                                path.AddBezier(x,y,x+step*0.25f,y-4,x+step*0.75f,y+4,x+step,y);
                            }
                            g.DrawPath(pen,path);
                        }
                    }
                    else g.DrawLine(pen,r.Left,y,r.Right,y);
                }
            }
            ClearSelection();
        }

        private void UndoMark()
        {
            if (_marks.Count == 0) return;
            var entry = _marks[_marks.Count-1];
            _marks.RemoveAt(_marks.Count-1);
            using (entry.Item2)
            using (var g = Graphics.FromImage(_bmp))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImageUnscaled(entry.Item2,entry.Item1.Location);
            }
            ClearSelection();
        }
    }
}
