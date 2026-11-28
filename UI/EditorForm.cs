using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using Microsoft.VisualBasic;

namespace SnapPin
{
    internal enum EditorTool
    {
        Rect,
        Ellipse,
        RoundRect,
        Arrow,
        DoubleArrow,
        ReverseArrow,
        CurvedArrow,
        Line,
        Pen,
        Text,
        Mosaic,
        Number,
        Highlight,
        Eraser,
        Eyedropper,
        Mouse
    }

    internal sealed class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
        }
    }

    /// <summary>截图后的标注编辑窗：矩形/椭圆/箭头/画笔/文字/马赛克/序号/高亮，可撤销、复制、保存、贴图。</summary>
    internal sealed class EditorForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(30, 136, 229);
        private static readonly string[] Palette =
        {
            "E53935", "FB8C00", "FDD835", "43A047", "00ACC1",
            "1E88E5", "8E24AA", "212121", "FFFFFF"
        };

        private Bitmap _bmp;
        private readonly Bitmap _original;
        private double _scale = 1.0;

        private readonly DoubleBufferedPanel _canvas = new DoubleBufferedPanel();
        private readonly ToolStrip _bar = new ToolStrip();
        private readonly List<ToolStripButton> _toolButtons = new List<ToolStripButton>();
        private readonly List<Bitmap> _undo = new List<Bitmap>();
        private readonly List<Bitmap> _redo = new List<Bitmap>();

        private EditorTool _tool = EditorTool.Rect;
        private Color _ink = Color.FromArgb(0xE5, 0x39, 0x35);
        private int _width = 3;

        private bool _drawing;
        private Point _p1;
        private Point _p2;
        private Point _last;
        private int _numberNext = 1;
        private bool _dash;
        private bool _textFill;

        private readonly Font _textFontBase = new Font("Microsoft YaHei", 10f);

        public EditorForm(Bitmap image)
        {
            _original = image;
            _bmp = image;

            Text = "SnapPin 编辑";
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(32, 34, 38);
            KeyPreview = true;
            DoubleBuffered = true;

            BuildToolbar();
            BuildCanvas();
            ComputeScale();
        }

        private void BuildCanvas()
        {
            _canvas.Dock = DockStyle.Fill;
            _canvas.BackColor = Color.FromArgb(45, 47, 52);
            _canvas.AutoScroll = true;
            _canvas.Paint += CanvasPaint;
            _canvas.MouseDown += CanvasMouseDown;
            _canvas.MouseMove += CanvasMouseMove;
            _canvas.MouseUp += CanvasMouseUp;
            _canvas.MouseEnter += delegate { _canvas.Focus(); };
            Controls.Add(_canvas);
            _canvas.SendToBack();
        }

        private void BuildToolbar()
        {
            _bar.Dock = DockStyle.Top;
            _bar.GripStyle = ToolStripGripStyle.Hidden;
            _bar.Padding = new Padding(4, 3, 4, 3);
            _bar.Font = new Font("Microsoft YaHei", 9f);
            _bar.RenderMode = ToolStripRenderMode.Professional;
            _bar.ShowItemToolTips = true;

            AddToolButton("矩形", EditorTool.Rect);
            AddToolButton("椭圆", EditorTool.Ellipse);
            AddToolButton("圆角", EditorTool.RoundRect);
            AddToolButton("箭头", EditorTool.Arrow);
            AddToolButton("双箭头", EditorTool.DoubleArrow);
            AddToolButton("直线", EditorTool.Line);
            AddToolButton("画笔", EditorTool.Pen);
            AddToolButton("文字", EditorTool.Text);
            AddToolButton("马赛克", EditorTool.Mosaic);
            AddToolButton("序号", EditorTool.Number);
            AddToolButton("高亮", EditorTool.Highlight);

            _bar.Items.Add(new ToolStripSeparator());

            ToolStripDropDownButton colorBtn = new ToolStripDropDownButton("颜色");
            colorBtn.ShowDropDownArrow = false;
            foreach (string hex in Palette)
            {
                Color c = ColorTranslator.FromHtml("#" + hex);
                ToolStripMenuItem item = new ToolStripMenuItem(hex, MakeSwatch(c));
                item.Tag = c;
                item.Click += delegate(object sender, EventArgs e)
                {
                    ToolStripMenuItem mi = (ToolStripMenuItem)sender;
                    _ink = (Color)mi.Tag;
                    colorBtn.Image = MakeSwatch(_ink);
                };
                colorBtn.DropDownItems.Add(item);
            }
            colorBtn.Image = MakeSwatch(_ink);
            _bar.Items.Add(colorBtn);

            ToolStripDropDownButton widthBtn = new ToolStripDropDownButton("线宽");
            widthBtn.ShowDropDownArrow = false;
            foreach (int w in new int[] { 2, 3, 4, 6, 8 })
            {
                int width = w;
                ToolStripMenuItem item = new ToolStripMenuItem("线宽 " + width);
                item.Click += delegate
                {
                    _width = width;
                    widthBtn.Text = "线宽 " + width;
                };
                widthBtn.DropDownItems.Add(item);
            }
            _bar.Items.Add(widthBtn);

            ToolStripButton dashBtn = new ToolStripButton("虚线");
            dashBtn.CheckOnClick = true;
            dashBtn.ToolTipText = "矩形/椭圆/圆角/直线/箭头使用虚线描边";
            dashBtn.CheckedChanged += delegate { _dash = dashBtn.Checked; };
            _bar.Items.Add(dashBtn);

            ToolStripButton fillTextBtn = new ToolStripButton("文字底色");
            fillTextBtn.CheckOnClick = true;
            fillTextBtn.ToolTipText = "文字标注带纯色底块，避免压住背景";
            fillTextBtn.CheckedChanged += delegate { _textFill = fillTextBtn.Checked; };
            _bar.Items.Add(fillTextBtn);

            _bar.Items.Add(new ToolStripSeparator());

            ToolStripButton undoBtn = new ToolStripButton("撤销");
            undoBtn.ToolTipText = HkText(AppSettings.Current.EditorUndoHotkey, "撤销");
            undoBtn.Click += delegate { Undo(); };
            _bar.Items.Add(undoBtn);

            ToolStripButton copyBtn = new ToolStripButton("复制");
            copyBtn.ToolTipText = HkText(AppSettings.Current.EditorCopyHotkey, "复制");
            copyBtn.Click += delegate { CopyToClipboard(); };
            _bar.Items.Add(copyBtn);

            ToolStripButton copyFileBtn = new ToolStripButton("复制文件");
            copyFileBtn.ToolTipText = HkText(AppSettings.Current.EditorCopyFileHotkey, "复制文件") + "：复制为 PNG 文件，可粘贴到资源管理器/聊天窗口";
            copyFileBtn.Click += delegate { CopyAsFile(); };
            _bar.Items.Add(copyFileBtn);

            ToolStripButton saveBtn = new ToolStripButton("保存");
            saveBtn.ToolTipText = HkText(AppSettings.Current.EditorSaveHotkey, "保存");
            saveBtn.Click += delegate { SaveToFile(); };
            _bar.Items.Add(saveBtn);

            ToolStripButton pinBtn = new ToolStripButton("贴图");
            pinBtn.ToolTipText = HkText(AppSettings.Current.EditorPinHotkey, "贴图") + "：把当前画面贴到屏幕上";
            pinBtn.Click += delegate { PinIt(); };
            _bar.Items.Add(pinBtn);

            ToolStripButton closeBtn = new ToolStripButton("关闭");
            closeBtn.Click += delegate { Close(); };
            _bar.Items.Add(closeBtn);

            Controls.Add(_bar);
        }

        private void AddToolButton(string text, EditorTool tool)
        {
            ToolStripButton btn = new ToolStripButton(text);
            btn.CheckOnClick = false;
            btn.Tag = tool;
            btn.Padding = new Padding(2);
            btn.Click += delegate
            {
                _tool = tool;
                UpdateToolState();
            };
            _bar.Items.Add(btn);
            _toolButtons.Add(btn);
        }

        private void UpdateToolState()
        {
            foreach (ToolStripButton b in _toolButtons)
                b.Checked = ((EditorTool)b.Tag) == _tool;
        }

        private static string HkText(string key, string fallback)
        {
            return string.IsNullOrEmpty(key) ? fallback : key;
        }

        private static Image MakeSwatch(Color c)
        {
            Bitmap bmp = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.FillRectangle(new SolidBrush(c), 0, 0, 16, 16);
                g.DrawRectangle(Pens.DimGray, 0, 0, 15, 15);
            }
            return bmp;
        }

        private void ComputeScale()
        {
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;

            double maxW = Math.Max(420, wa.Width * 0.88 - 60);
            double maxH = Math.Max(300, wa.Height * 0.88 - 90);

            _scale = Math.Min(1.0, Math.Min(maxW / _bmp.Width, maxH / _bmp.Height));
            if (_scale < 0.15) _scale = 0.15;

            int viewW = (int)Math.Round(_bmp.Width * _scale);
            int viewH = (int)Math.Round(_bmp.Height * _scale);

            _canvas.AutoScrollMinSize = new Size(viewW + 2, viewH + 2);

            ClientSize = new Size(
                Math.Min(wa.Width - 20, Math.Max(1180, viewW + 24)),
                Math.Min(wa.Height - 20, Math.Max(520, viewH + _bar.Height + 24)));
            Location = new Point(
                wa.Left + (wa.Width - Width) / 2,
                wa.Top + (wa.Height - Height) / 2);
        }

        // ───────── 画布绘制 ─────────

        private void CanvasPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_canvas.BackColor);

            Point o = Origin();

            g.InterpolationMode = _scale < 1.0 ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            int vw = (int)Math.Round(_bmp.Width * _scale);
            int vh = (int)Math.Round(_bmp.Height * _scale);
            g.DrawImage(_bmp, new Rectangle(o.X, o.Y, vw, vh));

            if (_drawing && (_tool == EditorTool.Rect || _tool == EditorTool.Ellipse ||
                             _tool == EditorTool.RoundRect || _tool == EditorTool.Arrow ||
                             _tool == EditorTool.DoubleArrow || _tool == EditorTool.Line))
                DrawPreview(g, o);
        }

        /// <summary>图片在画布里的左上角：滚动了就按滚动位置，没滚动就把图片居中。</summary>
        private Point Origin()
        {
            int ox = _canvas.AutoScrollPosition.X;
            int oy = _canvas.AutoScrollPosition.Y;
            int vw = (int)Math.Round(_bmp.Width * _scale);
            int vh = (int)Math.Round(_bmp.Height * _scale);
            int freeX = Math.Max(0, _canvas.ClientSize.Width - vw);
            int freeY = Math.Max(0, _canvas.ClientSize.Height - vh);
            return new Point(ox + freeX / 2, oy + freeY / 2);
        }

        private PointF ToCanvas(Point img)
        {
            Point o = Origin();
            return new PointF(o.X + (float)(img.X * _scale), o.Y + (float)(img.Y * _scale));
        }

        private void DrawPreview(Graphics g, Point o)
        {
            PointF a = new PointF(o.X + (float)(_p1.X * _scale), o.Y + (float)(_p1.Y * _scale));
            PointF b = new PointF(o.X + (float)(_p2.X * _scale), o.Y + (float)(_p2.Y * _scale));
            float w = Math.Max(1f, (float)(_width * _scale));
            RectangleF rect = new RectangleF(
                Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
                Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

            using (Pen p = new Pen(_ink, w))
            {
                if (_dash) p.DashStyle = DashStyle.Dash;

                if (_tool == EditorTool.Rect) g.DrawRectangle(p, rect.X, rect.Y, rect.Width, rect.Height);
                else if (_tool == EditorTool.Ellipse) g.DrawEllipse(p, rect);
                else if (_tool == EditorTool.RoundRect)
                {
                    using (GraphicsPath path = RoundedRect(rect, Math.Max(6f, w * 3f)))
                        g.DrawPath(p, path);
                }
                else if (_tool == EditorTool.Arrow) DrawArrow(g, p, a, b, false);
                else if (_tool == EditorTool.DoubleArrow) DrawArrow(g, p, a, b, true);
                else if (_tool == EditorTool.Line) g.DrawLine(p, a, b);
            }
        }

        private static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            GraphicsPath path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void DrawArrow(Graphics g, Pen p, PointF a, PointF b, bool bothHeads)
        {
            double angle = Math.Atan2(b.Y - a.Y, b.X - a.X);
            float len = 10f + p.Width * 3f;
            float spread = 0.42f;

            g.DrawLine(p, a, b);

            DrawHead(g, p, b, angle, len, spread);
            if (bothHeads)
                DrawHead(g, p, a, angle + Math.PI, len, spread);
        }

        private static void DrawHead(Graphics g, Pen p, PointF tip, double angle, float len, float spread)
        {
            PointF s1 = new PointF(
                (float)(tip.X - len * Math.Cos(angle - spread)),
                (float)(tip.Y - len * Math.Sin(angle - spread)));
            PointF s2 = new PointF(
                (float)(tip.X - len * Math.Cos(angle + spread)),
                (float)(tip.Y - len * Math.Sin(angle + spread)));

            using (SolidBrush br = new SolidBrush(p.Color))
                g.FillPolygon(br, new PointF[] { tip, s1, s2 });
        }

        // ───────── 鼠标 ─────────

        private Point ToImage(Point p)
        {
            Point o = Origin();
            int x = (int)Math.Round((p.X - o.X) / _scale);
            int y = (int)Math.Round((p.Y - o.Y) / _scale);
            return new Point(x, y);
        }

        private Point Clamp(Point p)
        {
            return new Point(
                Math.Max(0, Math.Min(_bmp.Width - 1, p.X)),
                Math.Max(0, Math.Min(_bmp.Height - 1, p.Y)));
        }

        private void CanvasMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _canvas.Focus();

            Point p = Clamp(ToImage(e.Location));

            if (_tool == EditorTool.Text)
            {
                string text = Interaction.InputBox("输入要标注的文字：", "添加文字", "");
                if (!string.IsNullOrEmpty(text)) DrawText(p, text);
                return;
            }

            if (_tool == EditorTool.Number)
            {
                PushUndo();
                DrawNumber(p);
                return;
            }

            PushUndo();
            _drawing = true;
            _p1 = p;
            _p2 = p;
            _last = p;

            if (_tool == EditorTool.Pen) DrawPen(_last, p);
            else if (_tool == EditorTool.Highlight) DrawHighlight(_last, p);
            else if (_tool == EditorTool.Mosaic) PixelateAt(p);

            _canvas.Invalidate();
        }

        private void CanvasMouseMove(object sender, MouseEventArgs e)
        {
            if (!_drawing) return;

            Point p = Clamp(ToImage(e.Location));
            _p2 = p;

            if (_tool == EditorTool.Pen)
            {
                DrawPen(_last, p);
                _last = p;
            }
            else if (_tool == EditorTool.Highlight)
            {
                DrawHighlight(_last, p);
                _last = p;
            }
            else if (_tool == EditorTool.Mosaic)
            {
                PixelateAt(p);
            }

            _canvas.Invalidate();
        }

        private void CanvasMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !_drawing) return;

            _drawing = false;
            Point p = Clamp(ToImage(e.Location));
            _p2 = p;

            using (Graphics g = Graphics.FromImage(_bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen pen = new Pen(_ink, _width))
                {
                    if (_dash) pen.DashStyle = DashStyle.Dash;

                    Rectangle rect = new Rectangle(
                        Math.Min(_p1.X, _p2.X), Math.Min(_p1.Y, _p2.Y),
                        Math.Abs(_p1.X - _p2.X), Math.Abs(_p1.Y - _p2.Y));

                    if (_tool == EditorTool.Rect && rect.Width > 1 && rect.Height > 1)
                        g.DrawRectangle(pen, rect);
                    else if (_tool == EditorTool.Ellipse && rect.Width > 1 && rect.Height > 1)
                        g.DrawEllipse(pen, rect);
                    else if (_tool == EditorTool.RoundRect && rect.Width > 1 && rect.Height > 1)
                    {
                        using (GraphicsPath path = RoundedRect(rect, Math.Max(6f, _width * 3f)))
                            g.DrawPath(pen, path);
                    }
                    else if (_tool == EditorTool.Arrow)
                        DrawArrow(g, pen, _p1, _p2, false);
                    else if (_tool == EditorTool.DoubleArrow)
                        DrawArrow(g, pen, _p1, _p2, true);
                    else if (_tool == EditorTool.Line)
                        g.DrawLine(pen, _p1, _p2);
                }
            }

            _canvas.Invalidate();
        }

        // ───────── 各工具落笔 ─────────

        private void DrawPen(Point a, Point b)
        {
            using (Graphics g = Graphics.FromImage(_bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen p = new Pen(_ink, _width))
                {
                    p.LineJoin = LineJoin.Round;
                    g.DrawLine(p, a, b);
                }
            }
        }

        private void DrawHighlight(Point a, Point b)
        {
            using (Graphics g = Graphics.FromImage(_bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color c = Color.FromArgb(80, _ink.R, _ink.G, _ink.B);
                using (Pen p = new Pen(c, Math.Max(6, _width * 4)))
                {
                    p.LineJoin = LineJoin.Round;
                    g.DrawLine(p, a, b);
                }
            }
        }

        private void PixelateAt(Point p)
        {
            int brush = Math.Max(16, _width * 8);
            Rectangle area = new Rectangle(p.X - brush / 2, p.Y - brush / 2, brush, brush);
            area.Intersect(new Rectangle(0, 0, _bmp.Width, _bmp.Height));
            if (area.Width < 6 || area.Height < 6) return;

            int block = 8;
            int smallW = Math.Max(1, area.Width / block);
            int smallH = Math.Max(1, area.Height / block);

            using (Bitmap small = new Bitmap(smallW, smallH))
            {
                using (Graphics gs = Graphics.FromImage(small))
                {
                    gs.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    gs.DrawImage(_bmp, new Rectangle(0, 0, smallW, smallH), area, GraphicsUnit.Pixel);
                }
                using (Graphics g = Graphics.FromImage(_bmp))
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(small, area);
                }
            }
        }

        private void DrawText(Point p, string text)
        {
            PushUndo();
            float size = Math.Max(12f, 8f + _width * 2.2f);
            using (Font font = new Font("Microsoft YaHei", size, FontStyle.Regular, GraphicsUnit.Point))
            using (Graphics g = Graphics.FromImage(_bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

                if (_textFill)
                {
                    SizeF sz = g.MeasureString(text, font);
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(225, _ink)))
                        g.FillRectangle(bg, p.X - 4, p.Y - 2, sz.Width + 8, sz.Height + 4);

                    double lum = (_ink.R * 0.299 + _ink.G * 0.587 + _ink.B * 0.114) / 255.0;
                    using (SolidBrush fg = new SolidBrush(lum > 0.55 ? Color.Black : Color.White))
                        g.DrawString(text, font, fg, p.X, p.Y);
                }
                else
                {
                    using (SolidBrush shadow = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
                        g.DrawString(text, font, shadow, p.X + 1.5f, p.Y + 1.5f);
                    using (SolidBrush brush = new SolidBrush(_ink))
                        g.DrawString(text, font, brush, p.X, p.Y);
                }
            }
            _canvas.Invalidate();
        }

        private void DrawNumber(Point p)
        {
            int r = Math.Max(10, _width * 4);
            using (Graphics g = Graphics.FromImage(_bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush bg = new SolidBrush(_ink))
                    g.FillEllipse(bg, p.X - r, p.Y - r, r * 2, r * 2);
                using (Font f = new Font("Microsoft YaHei", r * 0.9f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush fg = new SolidBrush(Color.White))
                {
                    string s = _numberNext.ToString();
                    SizeF sz = g.MeasureString(s, f);
                    g.DrawString(s, f, fg, p.X - sz.Width / 2, p.Y - sz.Height / 2);
                }
            }
            _numberNext++;
            _canvas.Invalidate();
        }

        // ───────── 撤销 / 输出 ─────────

        private void PushUndo()
        {
            _undo.Add((Bitmap)_bmp.Clone());
            if (_undo.Count > 12)
            {
                _undo[0].Dispose();
                _undo.RemoveAt(0);
            }

            foreach (Bitmap b in _redo) b.Dispose();
            _redo.Clear();
        }

        private void Undo()
        {
            if (_undo.Count == 0) return;
            Bitmap last = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);

            _redo.Add((Bitmap)_bmp.Clone());
            if (_redo.Count > 12)
            {
                _redo[0].Dispose();
                _redo.RemoveAt(0);
            }

            Bitmap old = _bmp;
            _bmp = last;
            if (!ReferenceEquals(old, _original)) old.Dispose();

            _canvas.Invalidate();
        }

        private void Redo()
        {
            if (_redo.Count == 0) return;
            Bitmap next = _redo[_redo.Count - 1];
            _redo.RemoveAt(_redo.Count - 1);

            _undo.Add((Bitmap)_bmp.Clone());
            if (_undo.Count > 12)
            {
                _undo[0].Dispose();
                _undo.RemoveAt(0);
            }

            Bitmap old = _bmp;
            _bmp = next;
            if (!ReferenceEquals(old, _original)) old.Dispose();

            _canvas.Invalidate();
        }

        private void CopyToClipboard()
        {
            try
            {
                Clipboard.SetImage(new Bitmap(_bmp));
                Text = "SnapPin 编辑 · 已复制到剪贴板";
            }
            catch (Exception ex)
            {
                MessageBox.Show("复制失败：" + ex.Message, "SnapPin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void CopyAsFile()
        {
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "SnapPin");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "SnapPin_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
                _bmp.Save(file, ImageFormat.Png);

                DataObject data = new DataObject();
                data.SetData(DataFormats.FileDrop, new string[] { file });
                data.SetData(DataFormats.Bitmap, true, new Bitmap(_bmp));
                Clipboard.SetDataObject(data, true);

                Text = "SnapPin 编辑 · 已复制为文件";
            }
            catch (Exception ex)
            {
                MessageBox.Show("复制文件失败：" + ex.Message, "SnapPin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void SaveToFile()
        {
            AppSettings cfg = AppSettings.Current;
            string dir = cfg.EnsureSaveDir();

            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.InitialDirectory = dir;
                dlg.FileName = "SnapPin_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
                dlg.Filter = "PNG 图片|*.png|JPEG 图片|*.jpg|BMP 图片|*.bmp";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    ImageFormat fmt = ImageFormat.Png;
                    string ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
                    if (ext == ".jpg" || ext == ".jpeg") fmt = ImageFormat.Jpeg;
                    else if (ext == ".bmp") fmt = ImageFormat.Bmp;

                    _bmp.Save(dlg.FileName, fmt);
                    Text = "SnapPin 编辑 · 已保存 " + Path.GetFileName(dlg.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("保存失败：" + ex.Message, "SnapPin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void PinIt()
        {
            PinForm pin = new PinForm((Bitmap)_bmp.Clone());
            pin.Show();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            AppSettings cfg = AppSettings.Current;
            if (HotkeyDef.Matches(cfg.EditorCopyFileHotkey, e.KeyData)) { CopyAsFile(); e.Handled = true; }
            else if (HotkeyDef.Matches(cfg.EditorUndoHotkey, e.KeyData)) { Undo(); e.Handled = true; }
            else if (HotkeyDef.Matches(cfg.EditorRedoHotkey, e.KeyData)) { Redo(); e.Handled = true; }
            else if (HotkeyDef.Matches(cfg.EditorCopyHotkey, e.KeyData)) { CopyToClipboard(); e.Handled = true; }
            else if (HotkeyDef.Matches(cfg.EditorSaveHotkey, e.KeyData)) { SaveToFile(); e.Handled = true; }
            else if (HotkeyDef.Matches(cfg.EditorPinHotkey, e.KeyData)) { PinIt(); e.Handled = true; }
            else if (e.KeyCode == Keys.Escape) { Close(); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (Bitmap b in _undo) b.Dispose();
                _undo.Clear();
                foreach (Bitmap b in _redo) b.Dispose();
                _redo.Clear();
                if (!ReferenceEquals(_bmp, _original)) _bmp.Dispose();
                _original.Dispose();
                _textFontBase.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
