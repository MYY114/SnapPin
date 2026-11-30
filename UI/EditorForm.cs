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
        public event MouseEventHandler CtrlWheel;

        public DoubleBufferedPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) == Keys.Control)
            {
                MouseEventHandler handler = CtrlWheel;
                if (handler != null) handler(this, e);
                return;
            }
            base.OnMouseWheel(e);
        }
    }

    /// <summary>长截图结果编辑窗：沿用截图编辑器的图标工具条与二级选项条，并支持缩放、拖动和框选放大。</summary>
    internal sealed class EditorForm : Form
    {
        private static readonly Color Accent = Color.FromArgb(30, 136, 229);
        private static readonly Color PageBack = Color.FromArgb(245, 246, 248);
        private static readonly Color CanvasBack = Color.FromArgb(236, 238, 241);
        private static readonly Color Muted = Color.FromArgb(110, 116, 124);

        private readonly Bitmap _original;
        private Bitmap _bmp;
        private double _scale = 1.0;
        private bool _fitMode = true;

        private readonly DoubleBufferedPanel _canvas = new DoubleBufferedPanel();
        private EditorToolbar _bar;
        private EditorOptionsBar _options;
        private Label _status;
        private Label _zoomLabel;
        private Button _regionButton;

        private readonly List<Bitmap> _undo = new List<Bitmap>();
        private readonly List<Bitmap> _redo = new List<Bitmap>();

        private EditorTool _tool = EditorTool.Rect;
        private EditorTool _shapeTool = EditorTool.Rect;
        private EditorTool _arrowTool = EditorTool.Arrow;
        private Color _ink = Color.FromArgb(0xE5, 0x39, 0x35);
        private int _width = 3;
        private StrokeStyle _strokeStyle = StrokeStyle.Solid;
        private bool _shapeFill;
        private string _fontFamily = "Microsoft YaHei";
        private float _fontSize = 22f;
        private bool _bold;
        private bool _italic;
        private bool _textFill;
        private bool _textOutline;
        private bool _markerBrushMode;
        private bool _penLineMode;
        private bool _eraserBoxMode;
        private int _numberNext = 1;

        private bool _drawing;
        private Point _p1;
        private Point _p2;
        private Point _last;

        private bool _panning;
        private Point _panStart;
        private Point _panScrollStart;
        private bool _spaceDown;

        private bool _zoomSelecting;
        private bool _zoomMode;
        private Point _zoomStart;
        private Rectangle _zoomRect;

        private bool _eraserSelecting;
        private Point _eraseStart;
        private Rectangle _eraseRect;

        public EditorForm(Bitmap image)
        {
            _original = image;
            _bmp = image;

            Text = "SnapPin 长截图";
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = PageBack;
            ClientSize = new Size(1180, 760);
            MinimumSize = new Size(760, 480);
            KeyPreview = true;
            DoubleBuffered = true;

            BuildUi();
        }

        private void BuildUi()
        {
            BuildCanvas();
            BuildStatusBar();
            BuildToolbar();
            PositionChrome();
            ShowOptionsForTool();
        }

        private void BuildCanvas()
        {
            _canvas.Dock = DockStyle.Fill;
            _canvas.BackColor = CanvasBack;
            _canvas.AutoScroll = true;
            _canvas.TabStop = true;
            _canvas.Paint += CanvasPaint;
            _canvas.MouseDown += CanvasMouseDown;
            _canvas.MouseMove += CanvasMouseMove;
            _canvas.MouseUp += CanvasMouseUp;
            _canvas.CtrlWheel += CanvasMouseWheel;
            _canvas.MouseEnter += delegate { _canvas.Focus(); };
            Controls.Add(_canvas);
            _canvas.SendToBack();
        }

        private void BuildStatusBar()
        {
            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 34;
            bottom.BackColor = Color.FromArgb(250, 250, 251);

            _status = new Label();
            _status.Dock = DockStyle.Fill;
            _status.TextAlign = ContentAlignment.MiddleLeft;
            _status.Padding = new Padding(12, 0, 0, 0);
            _status.ForeColor = Muted;
            _status.Font = new Font("Microsoft YaHei UI", 8.5f);
            _status.Text = "Ctrl+滚轮缩放 · 空格拖动画面 · Alt+拖框放大";
            bottom.Controls.Add(_status);

            FlowLayoutPanel zoom = new FlowLayoutPanel();
            zoom.Dock = DockStyle.Right;
            zoom.Width = 390;
            zoom.FlowDirection = FlowDirection.LeftToRight;
            zoom.WrapContents = false;
            zoom.Padding = new Padding(0, 4, 8, 0);
            zoom.BackColor = Color.Transparent;

            _regionButton = MakeZoomButton("框选放大", 72);
            _regionButton.Click += delegate
            {
                _zoomMode = true;
                _canvas.Cursor = Cursors.Cross;
                _status.Text = "拖框选择要放大的区域";
                _canvas.Focus();
            };

            Button fit = MakeZoomButton("适应", 48);
            fit.Click += delegate { FitToWindow(); };
            Button actual = MakeZoomButton("1:1", 42);
            actual.Click += delegate { SetScale(1.0, null); };
            Button minus = MakeZoomButton("−", 28);
            minus.Click += delegate { SetScale(_scale / 1.2, null); };
            _zoomLabel = new Label();
            _zoomLabel.Width = 46;
            _zoomLabel.Height = 24;
            _zoomLabel.TextAlign = ContentAlignment.MiddleCenter;
            _zoomLabel.ForeColor = Color.FromArgb(60, 64, 70);
            _zoomLabel.Font = new Font("Microsoft YaHei UI", 8.5f);
            _zoomLabel.Text = "100%";
            Button plus = MakeZoomButton("+", 28);
            plus.Click += delegate { SetScale(_scale * 1.2, null); };

            zoom.Controls.Add(_regionButton);
            zoom.Controls.Add(fit);
            zoom.Controls.Add(actual);
            zoom.Controls.Add(minus);
            zoom.Controls.Add(_zoomLabel);
            zoom.Controls.Add(plus);
            bottom.Controls.Add(zoom);

            Controls.Add(bottom);
        }

        private static Button MakeZoomButton(string text, int width)
        {
            Button b = new Button();
            b.Text = text;
            b.Width = width;
            b.Height = 24;
            b.Margin = new Padding(3, 0, 0, 0);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = Color.Transparent;
            b.ForeColor = Color.FromArgb(60, 64, 70);
            b.Font = new Font("Microsoft YaHei UI", 8.5f);
            b.Cursor = Cursors.Hand;
            b.TabStop = false;
            return b;
        }

        private void BuildToolbar()
        {
            _bar = new EditorToolbar();
            _bar.ActiveTool = _tool;
            _bar.Ink = _ink;
            _bar.CommandClicked += OnToolbarCommand;
            _bar.CommandRightClicked += OnToolbarRightClick;
            _bar.ColorMarkClicked += ShowColorDialog;
            _bar.WheelStep += AdjustBrush;
            Controls.Add(_bar);

            _options = new EditorOptionsBar();
            _options.Visible = false;
            _options.ShapePicked += delegate(EditorTool tool)
            {
                _shapeTool = tool;
                SetTool(tool);
            };
            _options.ArrowPicked += delegate(EditorTool tool)
            {
                _arrowTool = tool;
                SetTool(tool);
            };
            _options.ColorPicked += delegate(Color color)
            {
                _ink = color;
                UpdateChrome();
            };
            _options.WidthPicked += delegate(int width)
            {
                _width = width;
                UpdateChrome();
            };
            _options.FillToggled += delegate(bool fill)
            {
                _shapeFill = fill;
                UpdateChrome();
            };
            _options.StrokeStyleToggled += delegate(StrokeStyle style)
            {
                _strokeStyle = style;
                UpdateChrome();
            };
            _options.BoldToggled += delegate(bool bold)
            {
                _bold = bold;
                UpdateChrome();
            };
            _options.ItalicToggled += delegate(bool italic)
            {
                _italic = italic;
                UpdateChrome();
            };
            _options.FontFamilyPicked += delegate(string family)
            {
                if (!string.IsNullOrEmpty(family)) _fontFamily = family;
                UpdateChrome();
            };
            _options.FontSizePicked += delegate(float size)
            {
                _fontSize = Math.Max(8f, Math.Min(96f, size));
                UpdateChrome();
            };
            _options.TextFillToggled += delegate(bool fill)
            {
                _textFill = fill;
                UpdateChrome();
            };
            _options.TextOutlineToggled += delegate(bool outline)
            {
                _textOutline = outline;
                UpdateChrome();
            };
            _options.MarkerBrushToggled += delegate(bool brush)
            {
                _markerBrushMode = brush;
                UpdateChrome();
            };
            _options.PenLineToggled += delegate(bool line)
            {
                _penLineMode = line;
                UpdateChrome();
            };
            _options.EraserBoxToggled += delegate(bool box)
            {
                _eraserBoxMode = box;
                UpdateChrome();
            };
            _options.WheelStep += AdjustBrush;
            Controls.Add(_options);
        }

        private static bool IsShapeTool(EditorTool tool)
        {
            return tool == EditorTool.Rect || tool == EditorTool.Ellipse ||
                   tool == EditorTool.RoundRect || tool == EditorTool.Line ||
                   tool == EditorTool.Number;
        }

        private static bool IsArrowTool(EditorTool tool)
        {
            return tool == EditorTool.Arrow || tool == EditorTool.DoubleArrow ||
                   tool == EditorTool.ReverseArrow || tool == EditorTool.CurvedArrow;
        }

        private static EditorOptionsKind KindForTool(EditorTool tool)
        {
            if (IsShapeTool(tool)) return EditorOptionsKind.Shape;
            if (IsArrowTool(tool)) return EditorOptionsKind.Arrow;
            if (tool == EditorTool.Pen) return EditorOptionsKind.Pen;
            if (tool == EditorTool.Highlight) return EditorOptionsKind.Marker;
            if (tool == EditorTool.Mosaic) return EditorOptionsKind.Mosaic;
            if (tool == EditorTool.Text) return EditorOptionsKind.Text;
            if (tool == EditorTool.Eraser) return EditorOptionsKind.Eraser;
            return EditorOptionsKind.None;
        }

        private void SetTool(EditorTool tool)
        {
            _tool = tool;
            _drawing = false;
            _eraserSelecting = false;
            _zoomMode = false;
            ShowOptionsForTool();
            UpdateChrome();
            _canvas.Cursor = tool == EditorTool.Mouse ? Cursors.Hand : Cursors.Cross;
            _canvas.Focus();
        }

        private void ShowOptionsForTool()
        {
            if (_options == null) return;
            EditorOptionsKind kind = KindForTool(_tool);
            if (kind == EditorOptionsKind.None)
            {
                _options.Visible = false;
                PositionChrome();
                return;
            }

            SyncOptions();
            _options.Kind = kind;
            _options.Visible = true;
            _options.BringToFront();
            PositionChrome();
        }

        private void SyncOptions()
        {
            if (_options == null) return;
            _options.ShapeTool = _shapeTool;
            _options.ArrowTool = _arrowTool;
            _options.Ink = _ink;
            _options.StrokeWidth = _width;
            _options.LineStyle = _strokeStyle;
            _options.ShapeFill = _shapeFill;
            _options.Bold = _bold;
            _options.Italic = _italic;
            _options.TextFill = _textFill;
            _options.TextOutline = _textOutline;
            _options.MarkerBrushMode = _markerBrushMode;
            _options.PenLineMode = _penLineMode;
            _options.EraserBoxMode = _eraserBoxMode;
            _options.FontFamilyName = _fontFamily;
            _options.FontSize = _fontSize;
        }

        private void UpdateChrome()
        {
            if (_bar != null)
            {
                _bar.ActiveTool = _tool;
                _bar.Ink = _ink;
                _bar.CanUndo = _undo.Count > 0;
                _bar.CanRedo = _redo.Count > 0;
                _bar.Invalidate();
            }
            if (_options != null && _options.Visible) SyncOptions();
            _canvas.Invalidate();
        }

        private void PositionChrome()
        {
            if (_bar == null || _canvas == null) return;

            int totalH = _bar.Height + (_options != null && _options.Visible ? _options.Height : 0);
            int x = Math.Max(8, (ClientSize.Width - _bar.Width) / 2);
            int bottom = _canvas.Bottom - 10;
            int y = Math.Max(8, bottom - totalH);

            _bar.AttachedBottom = _options != null && _options.Visible;
            if (_options != null) _options.AttachedTop = _options.Visible;

            _bar.Location = new Point(x, y);
            if (_options != null && _options.Visible)
                _options.Location = new Point(x, y + _bar.Height);

            _bar.BringToFront();
            if (_options != null && _options.Visible) _options.BringToFront();
        }

        // ───────── 工具条命令 ─────────

        private void OnToolbarCommand(int index)
        {
            switch (index)
            {
                case EditorToolbar.IconShape:
                    ShowShapeMenu();
                    break;
                case EditorToolbar.IconArrow:
                    ShowArrowMenu();
                    break;
                case EditorToolbar.IconPen:
                    SetTool(EditorTool.Pen);
                    break;
                case EditorToolbar.IconMarker:
                    SetTool(EditorTool.Highlight);
                    break;
                case EditorToolbar.IconMosaic:
                    SetTool(EditorTool.Mosaic);
                    break;
                case EditorToolbar.IconText:
                    SetTool(EditorTool.Text);
                    break;
                case EditorToolbar.IconEraser:
                    SetTool(EditorTool.Eraser);
                    break;
                case EditorToolbar.IconMount:
                    MountCurrent();
                    break;
                case EditorToolbar.IconUndo:
                    Undo();
                    break;
                case EditorToolbar.IconRedo:
                    Redo();
                    break;
                case EditorToolbar.IconClose:
                    Close();
                    break;
                case EditorToolbar.IconPin:
                    PinIt();
                    break;
                case EditorToolbar.IconSave:
                    SaveToFile();
                    break;
                case EditorToolbar.IconCopy:
                    CopyToClipboard();
                    break;
            }
        }

        private void OnToolbarRightClick(int index)
        {
            if (index == EditorToolbar.IconCopy) CopyAsFile();
        }

        private void ShowShapeMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.ShowImageMargin = false;
            menu.Font = new Font("Microsoft YaHei UI", 9f);
            AddToolMenuItem(menu, "矩形", EditorTool.Rect, _shapeTool);
            AddToolMenuItem(menu, "椭圆", EditorTool.Ellipse, _shapeTool);
            AddToolMenuItem(menu, "圆角矩形", EditorTool.RoundRect, _shapeTool);
            AddToolMenuItem(menu, "直线", EditorTool.Line, _shapeTool);
            AddToolMenuItem(menu, "序号", EditorTool.Number, _shapeTool);
            menu.Closed += delegate { menu.Dispose(); };
            menu.Show(_bar.MenuAnchorScreen(EditorToolbar.IconShape));
        }

        private void ShowArrowMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.ShowImageMargin = false;
            menu.Font = new Font("Microsoft YaHei UI", 9f);
            AddArrowMenuItem(menu, "单向箭头", EditorTool.Arrow);
            AddArrowMenuItem(menu, "双向箭头", EditorTool.DoubleArrow);
            AddArrowMenuItem(menu, "反向箭头", EditorTool.ReverseArrow);
            AddArrowMenuItem(menu, "曲线箭头", EditorTool.CurvedArrow);
            menu.Closed += delegate { menu.Dispose(); };
            menu.Show(_bar.MenuAnchorScreen(EditorToolbar.IconArrow));
        }

        private void AddToolMenuItem(ContextMenuStrip menu, string text, EditorTool tool, EditorTool current)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(text);
            item.Checked = tool == current;
            item.Click += delegate
            {
                _shapeTool = tool;
                SetTool(tool);
            };
            menu.Items.Add(item);
        }

        private void AddArrowMenuItem(ContextMenuStrip menu, string text, EditorTool tool)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(text);
            item.Checked = tool == _arrowTool;
            item.Click += delegate
            {
                _arrowTool = tool;
                SetTool(tool);
            };
            menu.Items.Add(item);
        }

        private void ShowColorDialog()
        {
            using (ColorDialog dlg = new ColorDialog())
            {
                dlg.Color = _ink;
                dlg.FullOpen = true;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _ink = dlg.Color;
                    UpdateChrome();
                }
            }
        }

        private void AdjustBrush(int step)
        {
            if (_tool == EditorTool.Text)
                _fontSize = Math.Max(8f, Math.Min(96f, _fontSize + step * 2f));
            else
                _width = Math.Max(1, Math.Min(30, _width + step));
            UpdateChrome();
        }

        private void MountCurrent()
        {
            try
            {
                MountForm.ShowMounted((Bitmap)_bmp.Clone(), Screen.FromControl(this));
                _status.Text = "已挂载到屏幕顶部";
            }
            catch (Exception ex)
            {
                _status.Text = "挂载失败：" + ex.Message;
            }
        }

        // ───────── 缩放 / 画面定位 ─────────

        private void FitToWindow()
        {
            if (_canvas.ClientSize.Width < 20 || _canvas.ClientSize.Height < 20) return;
            double maxW = Math.Max(100, _canvas.ClientSize.Width - 48);
            double maxH = Math.Max(100, _canvas.ClientSize.Height - 128);
            double fitW = maxW / _bmp.Width;
            double fitH = maxH / _bmp.Height;

            // 超长图先保证宽度可读，纵向用滚动查看；普通比例图整体适应窗口。
            double scale = ((double)_bmp.Height / _bmp.Width > 2.2)
                ? fitW
                : Math.Min(fitW, fitH);
            scale = Math.Min(1.0, scale);
            scale = Math.Max(0.05, scale);
            _scale = scale;
            _fitMode = true;
            UpdateScrollSize();
            _canvas.AutoScrollPosition = Point.Empty;
            UpdateZoomLabel();
            _canvas.Invalidate();
            PositionChrome();
        }

        private void SetScale(double scale, Point? anchor)
        {
            if (_bmp == null) return;
            scale = Math.Max(0.05, Math.Min(8.0, scale));
            if (Math.Abs(scale - _scale) < 0.0001) return;

            Point a = anchor ?? new Point(_canvas.ClientSize.Width / 2, _canvas.ClientSize.Height / 2);
            Point oldOrigin = Origin();
            double imageX = (a.X - oldOrigin.X) / _scale;
            double imageY = (a.Y - oldOrigin.Y) / _scale;

            _scale = scale;
            _fitMode = false;
            UpdateScrollSize();

            int vw = (int)Math.Round(_bmp.Width * _scale);
            int vh = (int)Math.Round(_bmp.Height * _scale);
            int freeX = Math.Max(0, _canvas.ClientSize.Width - vw);
            int freeY = Math.Max(0, _canvas.ClientSize.Height - vh);
            int desiredX = a.X - (int)Math.Round(imageX * _scale);
            int desiredY = a.Y - (int)Math.Round(imageY * _scale);
            int scrollX = Math.Max(0, freeX / 2 - desiredX);
            int scrollY = Math.Max(0, freeY / 2 - desiredY);

            _canvas.AutoScrollPosition = new Point(scrollX, scrollY);
            UpdateZoomLabel();
            _canvas.Invalidate();
        }

        private void CenterOnImagePoint(Point imagePoint)
        {
            int vw = (int)Math.Round(_bmp.Width * _scale);
            int vh = (int)Math.Round(_bmp.Height * _scale);
            int freeX = Math.Max(0, _canvas.ClientSize.Width - vw);
            int freeY = Math.Max(0, _canvas.ClientSize.Height - vh);
            int desiredX = _canvas.ClientSize.Width / 2 - (int)Math.Round(imagePoint.X * _scale);
            int desiredY = _canvas.ClientSize.Height / 2 - (int)Math.Round(imagePoint.Y * _scale);
            int scrollX = Math.Max(0, freeX / 2 - desiredX);
            int scrollY = Math.Max(0, freeY / 2 - desiredY);
            _canvas.AutoScrollPosition = new Point(scrollX, scrollY);
        }

        private void ZoomToRect(Rectangle imageRect)
        {
            if (imageRect.Width < 4 || imageRect.Height < 4) return;
            double maxW = Math.Max(100, _canvas.ClientSize.Width - 56);
            double maxH = Math.Max(100, _canvas.ClientSize.Height - 136);
            double scale = Math.Min(maxW / imageRect.Width, maxH / imageRect.Height);
            scale = Math.Max(0.05, Math.Min(8.0, scale));
            _scale = scale;
            _fitMode = false;
            UpdateScrollSize();
            CenterOnImagePoint(new Point(imageRect.Left + imageRect.Width / 2, imageRect.Top + imageRect.Height / 2));
            UpdateZoomLabel();
            _canvas.Invalidate();
        }

        private void UpdateScrollSize()
        {
            int vw = Math.Max(1, (int)Math.Round(_bmp.Width * _scale));
            int vh = Math.Max(1, (int)Math.Round(_bmp.Height * _scale));
            _canvas.AutoScrollMinSize = new Size(vw + 2, vh + 130);
        }

        private void UpdateZoomLabel()
        {
            if (_zoomLabel != null)
                _zoomLabel.Text = ((int)Math.Round(_scale * 100)).ToString() + "%";
        }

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

        private Point ToImage(Point p)
        {
            Point o = Origin();
            return new Point(
                (int)Math.Round((p.X - o.X) / _scale),
                (int)Math.Round((p.Y - o.Y) / _scale));
        }

        private PointF ToCanvas(Point img)
        {
            Point o = Origin();
            return new PointF(o.X + (float)(img.X * _scale), o.Y + (float)(img.Y * _scale));
        }

        private RectangleF ToCanvas(Rectangle img)
        {
            PointF a = ToCanvas(new Point(img.Left, img.Top));
            PointF b = ToCanvas(new Point(img.Right, img.Bottom));
            return new RectangleF(a.X, a.Y, b.X - a.X, b.Y - a.Y);
        }

        // ───────── 画布绘制 ─────────

        private void CanvasPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(CanvasBack);

            Point o = Origin();
            int vw = (int)Math.Round(_bmp.Width * _scale);
            int vh = (int)Math.Round(_bmp.Height * _scale);
            Rectangle dest = new Rectangle(o.X, o.Y, vw, vh);

            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(28, 0, 0, 0)))
                g.FillRectangle(shadow, dest.X + 3, dest.Y + 4, dest.Width, dest.Height);

            g.InterpolationMode = _scale < 1.0 ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(_bmp, dest);
            using (Pen border = new Pen(Color.FromArgb(210, 214, 220)))
                g.DrawRectangle(border, dest.X, dest.Y, dest.Width - 1, dest.Height - 1);

            if (_drawing && IsShapeTool(_tool) && _tool != EditorTool.Number)
                DrawPreview(g, o);
            if (_drawing && IsArrowTool(_tool))
                DrawPreview(g, o);

            if (_eraserSelecting)
            {
                RectangleF r = ToCanvas(_eraseRect);
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(70, 229, 57, 53)))
                    g.FillRectangle(fill, r);
                using (Pen pen = new Pen(Color.FromArgb(220, 229, 57, 53), 1.4f))
                {
                    pen.DashStyle = DashStyle.Dash;
                    g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                }
            }

            if (_zoomSelecting)
            {
                RectangleF r = ToCanvas(_zoomRect);
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(38, 30, 136, 229)))
                    g.FillRectangle(fill, r);
                using (Pen pen = new Pen(Accent, 1.4f))
                {
                    pen.DashStyle = DashStyle.Dash;
                    g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                }
            }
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
                ApplyStroke(p);
                if (_shapeFill && _tool != EditorTool.Line && !IsArrowTool(_tool))
                {
                    using (SolidBrush br = new SolidBrush(Color.FromArgb(70, _ink)))
                    {
                        if (_tool == EditorTool.Rect) g.FillRectangle(br, rect);
                        else if (_tool == EditorTool.Ellipse) g.FillEllipse(br, rect);
                        else if (_tool == EditorTool.RoundRect)
                        {
                            using (GraphicsPath path = RoundedRect(rect, Math.Max(6f, w * 3f)))
                                g.FillPath(br, path);
                        }
                    }
                }

                if (_tool == EditorTool.Rect) g.DrawRectangle(p, rect.X, rect.Y, rect.Width, rect.Height);
                else if (_tool == EditorTool.Ellipse) g.DrawEllipse(p, rect);
                else if (_tool == EditorTool.RoundRect)
                {
                    using (GraphicsPath path = RoundedRect(rect, Math.Max(6f, w * 3f)))
                        g.DrawPath(p, path);
                }
                else if (_tool == EditorTool.Line) g.DrawLine(p, a, b);
                else if (_tool == EditorTool.Arrow) DrawArrow(g, p, a, b, false);
                else if (_tool == EditorTool.DoubleArrow) DrawArrow(g, p, a, b, true);
                else if (_tool == EditorTool.ReverseArrow) DrawReverseArrow(g, p, a, b);
                else if (_tool == EditorTool.CurvedArrow) DrawCurvedArrow(g, p, a, b);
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
            if (bothHeads) DrawHead(g, p, a, angle + Math.PI, len, spread);
        }

        private static void DrawReverseArrow(Graphics g, Pen p, PointF a, PointF b)
        {
            g.DrawLine(p, a, b);
            double angle = Math.Atan2(a.Y - b.Y, a.X - b.X);
            DrawHead(g, p, a, angle, 10f + p.Width * 3f, 0.42f);
        }

        private static void DrawCurvedArrow(Graphics g, Pen p, PointF a, PointF b)
        {
            float dx = b.X - a.X;
            float dy = b.Y - a.Y;
            PointF c1 = new PointF(a.X + dx * 0.25f - dy * 0.18f, a.Y + dy * 0.25f + dx * 0.18f);
            PointF c2 = new PointF(a.X + dx * 0.72f - dy * 0.12f, a.Y + dy * 0.72f + dx * 0.12f);
            g.DrawBezier(p, a, c1, c2, b);
            double angle = Math.Atan2(b.Y - c2.Y, b.X - c2.X);
            DrawHead(g, p, b, angle, 10f + p.Width * 3f, 0.42f);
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

        private void ApplyStroke(Pen pen)
        {
            pen.DashCap = DashCap.Round;
            if (_strokeStyle == StrokeStyle.Dash) pen.DashStyle = DashStyle.Dash;
            else if (_strokeStyle == StrokeStyle.Dot) pen.DashStyle = DashStyle.Dot;
        }

        // ───────── 鼠标 ─────────

        private Point Clamp(Point p)
        {
            return new Point(
                Math.Max(0, Math.Min(_bmp.Width - 1, p.X)),
                Math.Max(0, Math.Min(_bmp.Height - 1, p.Y)));
        }

        private void CanvasMouseWheel(object sender, MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) != Keys.Control) return;
            if (_bmp == null) return;

            double factor = e.Delta > 0 ? 1.12 : 1.0 / 1.12;
            SetScale(_scale * factor, e.Location);
            _status.Text = "缩放 " + ((int)Math.Round(_scale * 100)) + "% · Ctrl+滚轮 / 底部滑块可调整";
        }

        private void CanvasMouseDown(object sender, MouseEventArgs e)
        {
            _canvas.Focus();

            if (e.Button == MouseButtons.Middle || (_spaceDown && e.Button == MouseButtons.Left))
            {
                StartPan(e.Location);
                return;
            }

            if (e.Button != MouseButtons.Left) return;

            if (_tool == EditorTool.Mouse)
            {
                StartPan(e.Location);
                return;
            }

            if (_zoomMode || (ModifierKeys & Keys.Alt) == Keys.Alt)
            {
                _zoomSelecting = true;
                _zoomStart = Clamp(ToImage(e.Location));
                _zoomRect = new Rectangle(_zoomStart, Size.Empty);
                _canvas.Cursor = Cursors.Cross;
                _canvas.Capture = true;
                _canvas.Invalidate();
                return;
            }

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

            if (_tool == EditorTool.Eraser)
            {
                if (_eraserBoxMode)
                {
                    PushUndo();
                    _eraserSelecting = true;
                    _eraseStart = p;
                    _eraseRect = new Rectangle(p, Size.Empty);
                    _canvas.Capture = true;
                    _canvas.Invalidate();
                    return;
                }

                PushUndo();
                _drawing = true;
                _last = p;
                EraseAt(p, p);
                _canvas.Invalidate();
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
            if (_panning)
            {
                int dx = e.X - _panStart.X;
                int dy = e.Y - _panStart.Y;
                _canvas.AutoScrollPosition = new Point(
                    Math.Max(0, _panScrollStart.X - dx),
                    Math.Max(0, _panScrollStart.Y - dy));
                return;
            }

            if (_zoomSelecting)
            {
                Point p = Clamp(ToImage(e.Location));
                _zoomRect = RectFromPoints(_zoomStart, p);
                _canvas.Invalidate();
                return;
            }

            if (_eraserSelecting)
            {
                Point p = Clamp(ToImage(e.Location));
                _eraseRect = RectFromPoints(_eraseStart, p);
                _canvas.Invalidate();
                return;
            }

            if (!_drawing) return;

            Point q = Clamp(ToImage(e.Location));
            _p2 = q;

            if (_tool == EditorTool.Pen)
            {
                DrawPen(_last, q);
                _last = q;
            }
            else if (_tool == EditorTool.Highlight)
            {
                DrawHighlight(_last, q);
                _last = q;
            }
            else if (_tool == EditorTool.Mosaic)
            {
                PixelateAt(q);
            }
            else if (_tool == EditorTool.Eraser)
            {
                EraseAt(_last, q);
                _last = q;
            }

            _canvas.Invalidate();
        }

        private void CanvasMouseUp(object sender, MouseEventArgs e)
        {
            if (_panning)
            {
                _panning = false;
                _canvas.Capture = false;
                _canvas.Cursor = _tool == EditorTool.Mouse ? Cursors.Hand : Cursors.Cross;
                return;
            }

            if (_zoomSelecting)
            {
                _zoomSelecting = false;
                _canvas.Capture = false;
                Rectangle r = _zoomRect;
                _zoomMode = false;
                _status.Text = "Ctrl+滚轮缩放 · 空格拖动画面 · Alt+拖框放大";
                if (r.Width > 8 && r.Height > 8) ZoomToRect(r);
                _canvas.Cursor = Cursors.Cross;
                _canvas.Invalidate();
                return;
            }

            if (_eraserSelecting)
            {
                _eraserSelecting = false;
                _canvas.Capture = false;
                CommitEraserBox();
                _canvas.Invalidate();
                return;
            }

            if (e.Button != MouseButtons.Left || !_drawing) return;

            _drawing = false;
            Point p = Clamp(ToImage(e.Location));
            _p2 = p;

            using (Graphics g = Graphics.FromImage(_bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen pen = new Pen(_ink, _width))
                {
                    ApplyStroke(pen);

                    Rectangle rect = new Rectangle(
                        Math.Min(_p1.X, _p2.X), Math.Min(_p1.Y, _p2.Y),
                        Math.Abs(_p1.X - _p2.X), Math.Abs(_p1.Y - _p2.Y));

                    if (IsShapeTool(_tool) && _tool != EditorTool.Number)
                    {
                        if (_shapeFill)
                        {
                            using (SolidBrush br = new SolidBrush(Color.FromArgb(70, _ink)))
                            {
                                if (_tool == EditorTool.Rect) g.FillRectangle(br, rect);
                                else if (_tool == EditorTool.Ellipse) g.FillEllipse(br, rect);
                                else if (_tool == EditorTool.RoundRect)
                                {
                                    using (GraphicsPath path = RoundedRect(rect, Math.Max(6f, _width * 3f)))
                                        g.FillPath(br, path);
                                }
                            }
                        }

                        if (_tool == EditorTool.Rect && rect.Width > 1 && rect.Height > 1)
                            g.DrawRectangle(pen, rect);
                        else if (_tool == EditorTool.Ellipse && rect.Width > 1 && rect.Height > 1)
                            g.DrawEllipse(pen, rect);
                        else if (_tool == EditorTool.RoundRect && rect.Width > 1 && rect.Height > 1)
                        {
                            using (GraphicsPath path = RoundedRect(rect, Math.Max(6f, _width * 3f)))
                                g.DrawPath(pen, path);
                        }
                        else if (_tool == EditorTool.Line)
                            g.DrawLine(pen, _p1, _p2);
                    }
                    else if (_tool == EditorTool.Arrow)
                        DrawArrow(g, pen, _p1, _p2, false);
                    else if (_tool == EditorTool.DoubleArrow)
                        DrawArrow(g, pen, _p1, _p2, true);
                    else if (_tool == EditorTool.ReverseArrow)
                        DrawReverseArrow(g, pen, _p1, _p2);
                    else if (_tool == EditorTool.CurvedArrow)
                        DrawCurvedArrow(g, pen, _p1, _p2);
                }
            }

            UpdateChrome();
        }

        private void StartPan(Point client)
        {
            _panning = true;
            _panStart = client;
            _panScrollStart = new Point(-_canvas.AutoScrollPosition.X, -_canvas.AutoScrollPosition.Y);
            _canvas.Capture = true;
            _canvas.Cursor = Cursors.Hand;
        }

        private static Rectangle RectFromPoints(Point a, Point b)
        {
            return new Rectangle(
                Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
                Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        }

        private void CommitEraserBox()
        {
            Rectangle r = _eraseRect;
            r.Intersect(new Rectangle(0, 0, _bmp.Width, _bmp.Height));
            if (r.Width < 2 || r.Height < 2) return;

            using (Graphics g = Graphics.FromImage(_bmp))
            {
                g.DrawImage(_original, r, r, GraphicsUnit.Pixel);
            }
            UpdateChrome();
        }

        private void EraseAt(Point a, Point b)
        {
            int radius = Math.Max(3, _width * 2);
            using (Graphics g = Graphics.FromImage(_bmp))
            using (GraphicsPath path = new GraphicsPath())
            {
                if (a == b)
                {
                    path.AddEllipse(a.X - radius, a.Y - radius, radius * 2, radius * 2);
                }
                else
                {
                    path.AddLine(a, b);
                    using (Pen wide = new Pen(Color.Black, radius * 2))
                    {
                        wide.StartCap = LineCap.Round;
                        wide.EndCap = LineCap.Round;
                        wide.LineJoin = LineJoin.Round;
                        path.Widen(wide);
                    }
                }
                g.SetClip(path);
                g.DrawImageUnscaled(_original, 0, 0);
                g.ResetClip();
            }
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
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    ApplyStroke(p);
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
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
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
            float size = Math.Max(10f, _fontSize);
            FontStyle style = FontStyle.Regular;
            if (_bold) style |= FontStyle.Bold;
            if (_italic) style |= FontStyle.Italic;

            Font font;
            try { font = new Font(_fontFamily, size, style, GraphicsUnit.Pixel); }
            catch { font = new Font("Microsoft YaHei", size, style, GraphicsUnit.Pixel); }

            using (font)
            using (Graphics g = Graphics.FromImage(_bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

                if (_textFill)
                {
                    SizeF sz = g.MeasureString(text, font);
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(230, _ink)))
                        g.FillRectangle(bg, p.X - 4, p.Y - 2, sz.Width + 8, sz.Height + 4);

                    double lum = (_ink.R * 0.299 + _ink.G * 0.587 + _ink.B * 0.114) / 255.0;
                    using (SolidBrush fg = new SolidBrush(lum > 0.55 ? Color.Black : Color.White))
                        g.DrawString(text, font, fg, p.X, p.Y);
                }
                else
                {
                    if (_textOutline)
                    {
                        double lum = (_ink.R * 0.299 + _ink.G * 0.587 + _ink.B * 0.114) / 255.0;
                        using (SolidBrush outline = new SolidBrush(lum > 0.55 ? Color.Black : Color.White))
                        {
                            for (int dx = -1; dx <= 1; dx++)
                                for (int dy = -1; dy <= 1; dy++)
                                    if (dx != 0 || dy != 0)
                                        g.DrawString(text, font, outline, p.X + dx, p.Y + dy);
                        }
                    }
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
            UpdateChrome();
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

            UpdateChrome();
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

            UpdateChrome();
        }

        private void CopyToClipboard()
        {
            try
            {
                Clipboard.SetImage(new Bitmap(_bmp));
                _status.Text = "已复制到剪贴板";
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

                _status.Text = "已复制为文件";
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
                    _status.Text = "已保存 " + Path.GetFileName(dlg.FileName);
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

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            FitToWindow();
            _canvas.Focus();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_bar == null) return;
            if (_fitMode) FitToWindow();
            else
            {
                UpdateScrollSize();
                PositionChrome();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (e.KeyCode == Keys.Space && !e.Control && !e.Alt)
            {
                _spaceDown = true;
                _canvas.Cursor = Cursors.Hand;
                e.Handled = true;
                return;
            }

            if (e.Control && (e.KeyCode == Keys.Oemplus || e.KeyCode == Keys.Add))
            {
                SetScale(_scale * 1.2, null);
                e.Handled = true;
                return;
            }
            if (e.Control && (e.KeyCode == Keys.OemMinus || e.KeyCode == Keys.Subtract))
            {
                SetScale(_scale / 1.2, null);
                e.Handled = true;
                return;
            }
            if (e.Control && e.KeyCode == Keys.D0)
            {
                FitToWindow();
                e.Handled = true;
                return;
            }
            if (e.Control && e.KeyCode == Keys.D1)
            {
                SetScale(1.0, null);
                e.Handled = true;
                return;
            }

            AppSettings cfg = AppSettings.Current;
            if (HotkeyDef.Matches(cfg.EditorCopyFileHotkey, e.KeyData)) { CopyAsFile(); e.Handled = true; }
            else if (HotkeyDef.Matches(cfg.EditorUndoHotkey, e.KeyData)) { Undo(); e.Handled = true; }
            else if (HotkeyDef.Matches(cfg.EditorRedoHotkey, e.KeyData)) { Redo(); e.Handled = true; }
            else if (HotkeyDef.Matches(cfg.EditorCopyHotkey, e.KeyData)) { CopyToClipboard(); e.Handled = true; }
            else if (HotkeyDef.Matches(cfg.EditorSaveHotkey, e.KeyData)) { SaveToFile(); e.Handled = true; }
            else if (HotkeyDef.Matches(cfg.EditorPinHotkey, e.KeyData)) { PinIt(); e.Handled = true; }
            else if (e.KeyCode == Keys.Escape)
            {
                if (_zoomMode || _zoomSelecting)
                {
                    _zoomMode = false;
                    _zoomSelecting = false;
                    _canvas.Cursor = Cursors.Cross;
                    _status.Text = "Ctrl+滚轮缩放 · 空格拖动画面 · Alt+拖框放大";
                    _canvas.Invalidate();
                }
                else Close();
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (e.KeyCode == Keys.Space)
            {
                _spaceDown = false;
                _canvas.Cursor = _tool == EditorTool.Mouse ? Cursors.Hand : Cursors.Cross;
            }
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
            }
            base.Dispose(disposing);
        }
    }
}
