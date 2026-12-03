using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>截图标注图标工具条：浅灰底、蓝色细边、单排图标、无文字。</summary>
    internal sealed class EditorToolbar : Control
    {
        public const int IconCursor = 0; // 光标工具：选择/移动图层，拖动选区内部可整体移动选区
        public const int IconShape = 1;
        public const int IconArrow = 2;
        public const int IconPen = 3;
        public const int IconMarker = 4;
        public const int IconMosaic = 5;
        public const int IconText = 6;
        public const int IconEraser = 7;
        public const int IconMount = 8; // 顶部挂载：替代原吸管预留空槽
        public const int IconUndo = 9;
        public const int IconRedo = 10;
        public const int IconClose = 11;
        public const int IconPin = 12;
        public const int IconSave = 13;
        public const int IconCopy = 14;

        // 15 个 33px 槽位、总高 34、无左右留白。
        private const int Slot = 33;
        private const int Pad = 0;
        private const int Count = 15;
        private const int ButtonHeight = 32;
        private const int IconSize = 18;

        private static readonly Color BarBack = Color.FromArgb(242, 242, 242);
        private static readonly Color BorderColor = Color.FromArgb(32, 128, 240);
        private static readonly Color IconColor = Color.FromArgb(43, 45, 49);
        private static readonly Color DisabledColor = Color.FromArgb(136, 138, 142);
        private static readonly Color HoverBack = Color.FromArgb(230, 232, 235);
        private static readonly Color PressedBack = Color.FromArgb(214, 218, 223);
        private static readonly Color SeparatorColor = Color.FromArgb(158, 160, 164);

        private readonly ToolTip _tip = new ToolTip();
        private int _hover = -1;
        private int _pressed = -1;
        private bool _dotHover;
        private bool _attachedBottom;
        private string _tipText = "";

        public event Action<int> CommandClicked;
        public event Action<int> CommandRightClicked;
        public event Action ColorMarkClicked;
        public event Action<int> WheelStep;

        private EditorTool _activeTool;
        private Color _ink = Color.FromArgb(0xE5, 0x39, 0x35);
        private bool _canUndo;
        private bool _canRedo;
        private bool _cursorActive;

        public EditorToolbar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = BarBack;
            Size = new Size(PreferredWidth, BarHeight);
            _tip.InitialDelay = 350;
            _tip.ReshowDelay = 180;
            _tip.AutoPopDelay = 5000;
            UpdateRegion();
        }

        public static int PreferredWidth
        {
            get { return Pad * 2 + Slot * Count; }
        }

        public static int BarHeight
        {
            get { return 34; }
        }

        public EditorTool ActiveTool
        {
            get { return _activeTool; }
            set { _activeTool = value; Invalidate(); }
        }

        public bool CursorActive
        {
            get { return _cursorActive; }
            set { _cursorActive = value; Invalidate(); }
        }

        public Color Ink
        {
            get { return _ink; }
            set { _ink = value; Invalidate(); }
        }

        public bool CanUndo
        {
            get { return _canUndo; }
            set { _canUndo = value; Invalidate(); }
        }

        public bool CanRedo
        {
            get { return _canRedo; }
            set { _canRedo = value; Invalidate(); }
        }

        /// <summary>与二级选项条拼成同一个圆角容器时，底部不再画独立边框。</summary>
        public bool AttachedBottom
        {
            get { return _attachedBottom; }
            set
            {
                if (_attachedBottom == value) return;
                _attachedBottom = value;
                UpdateRegion();
                Invalidate();
            }
        }

        private int ActiveIconIndex()
        {
            switch (_activeTool)
            {
                case EditorTool.Mouse:
                    return CursorActive ? IconCursor : -1;
                case EditorTool.Rect:
                case EditorTool.Ellipse:
                case EditorTool.RoundRect:
                case EditorTool.Line:
                case EditorTool.Number:
                    return IconShape;
                case EditorTool.Arrow:
                case EditorTool.DoubleArrow:
                case EditorTool.ReverseArrow:
                case EditorTool.CurvedArrow:
                    return IconArrow;
                case EditorTool.Pen:
                    return IconPen;
                case EditorTool.Highlight:
                    return IconMarker;
                case EditorTool.Mosaic:
                    return IconMosaic;
                case EditorTool.Text:
                    return IconText;
                case EditorTool.Eraser:
                    return IconEraser;
                default:
                    return -1;
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateRegion();
        }

        private void UpdateRegion()
        {
            using (GraphicsPath path = RoundedRectPath(
                new RectangleF(0, 0, Width, Height), 3f, true, !_attachedBottom))
                Region = new Region(path);
        }

        private static int XFor(int index)
        {
            return Pad + index * Slot;
        }

        private Rectangle ButtonRect(int index)
        {
            return new Rectangle(XFor(index), (Height - ButtonHeight) / 2, Slot, ButtonHeight);
        }

        private Rectangle IconBox(int index)
        {
            Rectangle b = ButtonRect(index);
            return new Rectangle(b.X + (Slot - IconSize) / 2,
                                 b.Y + (ButtonHeight - IconSize) / 2,
                                 IconSize, IconSize);
        }

        private Rectangle DotRect
        {
            get
            {
                Rectangle b = ButtonRect(IconArrow);
                return new Rectangle(b.X + 24, 1, 6, 6);
            }
        }

        private static bool HasMenu(int index)
        {
            return index == IconShape || index == IconArrow;
        }

        private Rectangle MenuRect(int index)
        {
            Rectangle b = ButtonRect(index);
            return new Rectangle(b.Right - 12, b.Bottom - 12, 12, 12);
        }

        /// <summary>二级菜单的屏幕锚点：该图标按钮的左下角，菜单向下展开。</summary>
        public Point MenuAnchorScreen(int index)
        {
            Rectangle b = ButtonRect(index);
            return PointToScreen(new Point(b.Left, b.Bottom));
        }

        private static string Hk(string key)
        {
            return string.IsNullOrEmpty(key) ? "未设置" : key;
        }

        private static string TipFor(int index)
        {
            switch (index)
            {
                case IconCursor: return "光标：点选 / 拖动图层内容（再次点击关闭）";
                case IconShape: return "形状：矩形 / 椭圆 / 圆角矩形 / 直线 / 序号（点击展开菜单）";
                case IconArrow: return "箭头：单向 / 双向 / 反向 / 曲线（单击两次或按住拖动生成）";
                case IconPen: return "画笔";
                case IconMarker: return "高亮记号笔";
                case IconMosaic: return "马赛克";
                case IconText: return "文字（点击后直接在画面上输入；底色在颜色圆点里设置）";
                case IconEraser: return "橡皮擦";
                case IconMount: return "顶部挂载：悬停展开缩略图，可拖出为图片文件";
                case IconUndo: return "撤销  " + Hk(AppSettings.Current.EditorUndoHotkey);
                case IconRedo: return "重做  " + Hk(AppSettings.Current.EditorRedoHotkey);
                case IconClose: return "关闭  Esc";
                case IconPin: return "贴图  " + Hk(AppSettings.Current.EditorPinHotkey);
                case IconSave: return "保存  " + Hk(AppSettings.Current.EditorSaveHotkey);
                case IconCopy: return "复制  Enter / " + Hk(AppSettings.Current.EditorCopyHotkey) + "（右键复制为文件）";
            }
            return "";
        }

        private int HitButton(Point p)
        {
            for (int i = 0; i < Count; i++)
            {
                if (ButtonRect(i).Contains(p)) return i;
            }
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            RectangleF chrome = new RectangleF(0, 0, Width - 1, Height - 1);
            using (GraphicsPath fillPath = RoundedRectPath(chrome, 3f, true, !_attachedBottom))
            using (SolidBrush fill = new SolidBrush(BarBack))
                g.FillPath(fill, fillPath);

            using (GraphicsPath borderPath = BorderPath(chrome, 3f, true, !_attachedBottom))
            using (Pen border = new Pen(BorderColor, 1f))
                g.DrawPath(border, borderPath);

            int activeIndex = ActiveIconIndex();
            for (int i = 0; i < Count; i++)
            {
                Rectangle r = ButtonRect(i);
                bool active = i == activeIndex;
                if (active)
                {
                    using (GraphicsPath p = RoundedPath(new RectangleF(r.X + 1, r.Y + 2, r.Width - 2, r.Height - 4), 4f))
                    using (SolidBrush br = new SolidBrush(_pressed == i ? Color.FromArgb(21, 101, 192) : BorderColor))
                        g.FillPath(br, p);
                }
                else if (i == _pressed)
                {
                    using (GraphicsPath p = RoundedPath(new RectangleF(r.X + 1, r.Y + 2, r.Width - 2, r.Height - 4), 4f))
                    using (SolidBrush br = new SolidBrush(PressedBack))
                        g.FillPath(br, p);
                }
                else if (i == _hover)
                {
                    using (GraphicsPath p = RoundedPath(new RectangleF(r.X + 1, r.Y + 2, r.Width - 2, r.Height - 4), 4f))
                    using (SolidBrush br = new SolidBrush(HoverBack))
                        g.FillPath(br, p);
                }

                Color c = active ? Color.White : IconColor;
                if (!active && ((i == IconUndo && !_canUndo) || (i == IconRedo && !_canRedo)))
                    c = DisabledColor;
                DrawIcon(g, i, IconBox(i), c);
            }

            // 两个分组竖线：绘图工具与历史/窗口操作之间
            using (Pen sep = new Pen(SeparatorColor, 1f))
            {
                int x1 = Pad + 9 * Slot;
                int x2 = Pad + 12 * Slot;
                g.DrawLine(sep, x1, 8, x1, Height - 9);
                g.DrawLine(sep, x2, 8, x2, Height - 9);
            }

            Rectangle dot = DotRect;
            using (SolidBrush br = new SolidBrush(_ink))
                g.FillEllipse(br, dot);
            if (_dotHover)
            {
                using (Pen p = new Pen(Color.FromArgb(60, 0, 0, 0), 1f))
                    g.DrawEllipse(p, dot);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (!Focused) Focus();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);            bool dot = DotRect.Contains(e.Location);
            int hit = dot ? -1 : HitButton(e.Location);

            if (hit != _hover || dot != _dotHover)
            {
                _hover = hit;
                _dotHover = dot;
                string text = dot
                    ? "标注颜色 / 线宽 / 虚线 / 文字底色"
                    : (hit >= 0 ? TipFor(hit) : "");
                if (text != _tipText)
                {
                    _tipText = text;
                    _tip.SetToolTip(this, text);
                }
                Invalidate();
            }

            Cursor = (hit >= 0 || dot) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = -1;
            _dotHover = false;
            _pressed = -1;
            _tipText = "";
            _tip.SetToolTip(this, "");
            Cursor = Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            bool dot = DotRect.Contains(e.Location);
            int hit = dot ? -1 : HitButton(e.Location);

            if (e.Button == MouseButtons.Right)
            {
                if (dot) { if (ColorMarkClicked != null) ColorMarkClicked(); }
                else if (hit >= 0) { if (CommandRightClicked != null) CommandRightClicked(hit); }
                return;
            }

            if (e.Button != MouseButtons.Left) return;

            if (dot)
            {
                if (ColorMarkClicked != null) ColorMarkClicked();
                return;
            }

            if (hit >= 0)
            {
                _pressed = hit;
                Capture = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;

            int hit = HitButton(e.Location);
            int pressed = _pressed;
            _pressed = -1;
            Capture = false;
            Invalidate();

            if (pressed >= 0 && pressed == hit)
            {
                if (CommandClicked != null) CommandClicked(pressed);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (WheelStep != null) WheelStep(e.Delta > 0 ? 1 : -1);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tip.Dispose();
            }
            base.Dispose(disposing);
        }

        // ───────── 图标绘制 ─────────

        private static void DrawIcon(Graphics g, int index, Rectangle box, Color c)
        {
            float l = box.X;
            float t = box.Y;

            using (Pen pen = new Pen(c, 1.5f))
            {
                pen.LineJoin = LineJoin.Round;
                switch (index)
                {
                    case IconCursor: DrawCursorIcon(g, pen, l, t, c); break;
                    case IconShape: DrawShapeIcon(g, pen, l, t); break;
                    case IconArrow: DrawArrowIcon(g, pen, l, t, c); break;
                    case IconPen: DrawPenIcon(g, pen, l, t, c); break;
                    case IconMarker: DrawMarkerIcon(g, pen, l, t, c); break;
                    case IconMosaic: DrawMosaicIcon(g, pen, l, t, c); break;
                    case IconText: DrawTextIcon(g, c, box); break;
                    case IconEraser: DrawEraserIcon(g, pen, l, t, c); break;
                    case IconMount: DrawMountIcon(g, pen, l, t, c); break;
                    case IconUndo: DrawUndoIcon(g, pen, l, t, false); break;
                    case IconRedo: DrawUndoIcon(g, pen, l, t, true); break;
                    case IconClose: DrawCloseIcon(g, pen, l, t); break;
                    case IconPin: DrawPinIcon(g, pen, l, t, c); break;
                    case IconSave: DrawSaveIcon(g, pen, l, t); break;
                    case IconCopy: DrawCopyIcon(g, pen, l, t); break;
                }
            }
        }

        private static void DrawMenuCue(Graphics g, Rectangle button, Color iconColor)
        {
            // 右下角的小三角表示这个图标是“有二级菜单”的，左键点这里展开。
            PointF[] tri =
            {
                new PointF(button.Right - 8, button.Bottom - 7),
                new PointF(button.Right - 3, button.Bottom - 7),
                new PointF(button.Right - 5.5f, button.Bottom - 3.5f)
            };
            using (SolidBrush br = new SolidBrush(Color.FromArgb(170, iconColor)))
                g.FillPolygon(br, tri);
        }

        private static void DrawCursorIcon(Graphics g, Pen p, float x, float y, Color c)
        {
            // 四向移动光标：实心十字箭头，上下左右各一个箭头尖。
            using (SolidBrush br = new SolidBrush(c))
            {
                g.FillPolygon(br, new PointF[]
                {
                    new PointF(x + 9, y + 2),      // 上尖
                    new PointF(x + 11.4f, y + 4.6f),
                    new PointF(x + 11.4f, y + 6.8f),
                    new PointF(x + 16, y + 6.8f),  // 右臂上缘
                    new PointF(x + 16, y + 11.2f), // 右臂下缘
                    new PointF(x + 11.4f, y + 11.2f),
                    new PointF(x + 11.4f, y + 13.4f),
                    new PointF(x + 9, y + 16),     // 下尖
                    new PointF(x + 6.6f, y + 13.4f),
                    new PointF(x + 6.6f, y + 11.2f),
                    new PointF(x + 2, y + 11.2f),  // 左臂下缘
                    new PointF(x + 2, y + 6.8f),   // 左臂上缘
                    new PointF(x + 6.6f, y + 6.8f),
                    new PointF(x + 6.6f, y + 4.6f)
                });
            }
        }

        private static void DrawShapeIcon(Graphics g, Pen p, float x, float y)
        {
            // 形状图标：一个方框加一个重叠的圆，保持纯线条。
            using (GraphicsPath a = RoundedPath(new RectangleF(x + 1.5f, y + 1.5f, 10f, 9.5f), 1.4f))
                g.DrawPath(p, a);
            g.DrawEllipse(p, x + 7, y + 7, 9, 9);
        }

        private static void DrawArrowIcon(Graphics g, Pen p, float x, float y, Color c)
        {
            // 箭头带一个小折角，不是一条笔直斜线。
            g.DrawLine(p, x + 2, y + 16, x + 6, y + 10);
            g.DrawLine(p, x + 6, y + 10, x + 10, y + 14);
            g.DrawLine(p, x + 10, y + 14, x + 16, y + 3);

            using (SolidBrush br = new SolidBrush(c))
                g.FillPolygon(br, new PointF[]
                {
                    new PointF(x + 18, y + 1),
                    new PointF(x + 11, y + 4),
                    new PointF(x + 15, y + 8)
                });
        }

        private static void DrawPenIcon(Graphics g, Pen p, float x, float y, Color c)
        {
            PointF[] body =
            {
                new PointF(x + 3, y + 16),
                new PointF(x + 5, y + 11),
                new PointF(x + 13, y + 3),
                new PointF(x + 16, y + 6),
                new PointF(x + 8, y + 15),
                new PointF(x + 3, y + 16)
            };
            g.DrawPolygon(p, body);
            g.DrawLine(p, x + 5, y + 11, x + 8, y + 15);
            g.DrawLine(p, x + 12, y + 4, x + 15, y + 7);

            using (SolidBrush br = new SolidBrush(c))
            {
                // 圆笔帽
                g.FillEllipse(br, x + 13, y + 1, 4, 4);
                g.FillPolygon(br, new PointF[]
                {
                    new PointF(x + 3, y + 16),
                    new PointF(x + 4.2f, y + 13.2f),
                    new PointF(x + 6.2f, y + 16)
                });
            }
        }

        private static void DrawMarkerIcon(Graphics g, Pen p, float x, float y, Color c)
        {
            PointF[] body =
            {
                new PointF(x + 2, y + 15),
                new PointF(x + 5, y + 8),
                new PointF(x + 12, y + 2),
                new PointF(x + 16, y + 6),
                new PointF(x + 9, y + 14),
                new PointF(x + 4, y + 16)
            };
            g.DrawPolygon(p, body);
            g.DrawLine(p, x + 4.5f, y + 9.5f, x + 8, y + 14);

            using (SolidBrush br = new SolidBrush(c))
            {
                // 记号笔的粗笔帽和斜切笔尖
                g.FillPolygon(br, new PointF[]
                {
                    new PointF(x + 11.5f, y + 2.2f),
                    new PointF(x + 15.8f, y + 6.5f),
                    new PointF(x + 14, y + 8),
                    new PointF(x + 10, y + 4)
                });
                g.FillPolygon(br, new PointF[]
                {
                    new PointF(x + 2, y + 16),
                    new PointF(x + 3.2f, y + 10.5f),
                    new PointF(x + 7.5f, y + 16)
                });
            }
        }

        private static void DrawMosaicIcon(Graphics g, Pen p, float x, float y, Color c)
        {
            float s = 6.4f;
            g.DrawRectangle(p, x + 2.5f, y + 2.5f, s, s);
            g.DrawRectangle(p, x + 2.5f + s, y + 2.5f, s, s);
            g.DrawRectangle(p, x + 2.5f, y + 2.5f + s, s, s);
            g.DrawRectangle(p, x + 2.5f + s, y + 2.5f + s, s, s);

            using (SolidBrush br = new SolidBrush(c))
            {
                g.FillRectangle(br, x + 3.2f + s, y + 3.2f, s - 1.2f, s - 1.2f);
                g.FillRectangle(br, x + 3.2f, y + 3.2f + s, s - 1.2f, s - 1.2f);
            }
        }

        private static void DrawTextIcon(Graphics g, Color c, Rectangle box)
        {
            // 简洁的无衬线 T，只保留一横一竖。
            using (Pen thick = new Pen(c, 1.8f))
            {
                g.DrawLine(thick, box.X + 3, box.Y + 3, box.X + 15, box.Y + 3);
                g.DrawLine(thick, box.X + 9, box.Y + 3, box.X + 9, box.Y + 16);
            }
        }

        private static void DrawEraserIcon(Graphics g, Pen p, float x, float y, Color c)
        {
            PointF[] body =
            {
                new PointF(x + 2, y + 13),
                new PointF(x + 8, y + 3),
                new PointF(x + 17, y + 9),
                new PointF(x + 11, y + 18)
            };

            // 斜放橡皮：右下块实心，左上半块留白。
            using (SolidBrush br = new SolidBrush(c))
                g.FillPolygon(br, new PointF[]
                {
                    new PointF(x + 8, y + 3),
                    new PointF(x + 17, y + 9),
                    new PointF(x + 11, y + 18)
                });

            g.DrawPolygon(p, body);
            g.DrawLine(p, x + 3.2f, y + 11.8f, x + 11, y + 18);
        }

        private static void DrawMountIcon(Graphics g, Pen p, float x, float y, Color c)
        {
            // 顶部挂载：一根横杆垂下两根吊线，下面吊着一只画框。
            using (Pen rail = new Pen(p.Color, 1.9f))
            {
                rail.StartCap = LineCap.Round;
                rail.EndCap = LineCap.Round;
                g.DrawLine(rail, x + 0.8f, y + 2.6f, x + 17.2f, y + 2.6f);
            }

            g.DrawLine(p, x + 5.4f, y + 2.6f, x + 5.4f, y + 6f);
            g.DrawLine(p, x + 12.6f, y + 2.6f, x + 12.6f, y + 6f);

            using (GraphicsPath frame = RoundedPath(
                new RectangleF(x + 2.6f, y + 6f, 12.8f, 10.2f), 1.4f))
            {
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(235, 244, 255)))
                    g.FillPath(fill, frame);
                g.DrawPath(p, frame);
            }

            // 画框里的一笔小山，表明这是一张缩略图。
            g.DrawLines(p, new PointF[]
            {
                new PointF(x + 4.6f, y + 14.2f),
                new PointF(x + 7.6f, y + 9.6f),
                new PointF(x + 9.9f, y + 12.1f),
                new PointF(x + 11.2f, y + 10.6f),
                new PointF(x + 13.2f, y + 14.2f)
            });
        }

        private static void DrawUndoIcon(Graphics g, Pen p, float x, float y, bool redo)
        {
            GraphicsState state = g.Save();
            if (redo)
            {
                g.TranslateTransform(x + 18, y);
                g.ScaleTransform(-1, 1);
                x = 0;
                y = 0;
            }

            using (GraphicsPath body = new GraphicsPath())
            {
                body.AddBezier(x + 15, y + 15, x + 16, y + 8, x + 12, y + 4, x + 6, y + 4);
                using (Pen curve = new Pen(p.Color, 1.8f))
                    g.DrawPath(curve, body);
            }

            using (SolidBrush br = new SolidBrush(p.Color))
                g.FillPolygon(br, new PointF[]
                {
                    new PointF(x + 2, y + 4),
                    new PointF(x + 7, y + 1),
                    new PointF(x + 7, y + 7)
                });

            g.Restore(state);
        }

        private static void DrawCloseIcon(Graphics g, Pen p, float x, float y)
        {
            g.DrawLine(p, x + 4, y + 4, x + 16, y + 16);
            g.DrawLine(p, x + 16, y + 4, x + 4, y + 16);
        }

        private static void DrawPinIcon(Graphics g, Pen p, float x, float y, Color c)
        {
            // 简洁图钉：圆头 + 小梯形 + 细针。
            using (SolidBrush br = new SolidBrush(c))
            {
                g.FillEllipse(br, x + 7, y + 1, 5, 5);
                g.FillPolygon(br, new PointF[]
                {
                    new PointF(x + 5.5f, y + 6),
                    new PointF(x + 13.5f, y + 6),
                    new PointF(x + 11.5f, y + 10),
                    new PointF(x + 8.5f, y + 10)
                });
            }
            g.DrawLine(p, x + 10, y + 10, x + 14, y + 16);
        }

        private static void DrawSaveIcon(Graphics g, Pen p, float x, float y)
        {
            PointF[] body =
            {
                new PointF(x + 2, y + 2),
                new PointF(x + 13, y + 2),
                new PointF(x + 17, y + 6),
                new PointF(x + 17, y + 17),
                new PointF(x + 2, y + 17)
            };
            g.DrawPolygon(p, body);
            g.DrawRectangle(p, x + 5.5f, y + 2.5f, 8, 6);
            g.DrawRectangle(p, x + 5.5f, y + 11, 8, 6);
        }

        private static void DrawCopyIcon(Graphics g, Pen p, float x, float y)
        {
            g.DrawRectangle(p, x + 2, y + 2, 11, 12);
            g.DrawRectangle(p, x + 6, y + 5, 11, 12);
        }

        private static GraphicsPath RoundedRectPath(RectangleF r, float radius, bool roundTop, bool roundBottom)
        {
            GraphicsPath path = new GraphicsPath();
            if (r.Width < 1f || r.Height < 1f)
            {
                path.AddRectangle(r);
                return path;
            }

            float d = Math.Min(Math.Max(1f, radius * 2f), Math.Min(r.Width, r.Height));
            float tl = roundTop ? d : 0f;
            float tr = roundTop ? d : 0f;
            float br = roundBottom ? d : 0f;
            float bl = roundBottom ? d : 0f;

            path.StartFigure();
            if (tl > 0f) path.AddArc(r.X, r.Y, d, d, 180, 90);
            else path.AddLine(r.X, r.Y, r.X, r.Y);
            path.AddLine(r.X + tl, r.Y, r.Right - tr, r.Y);
            if (tr > 0f) path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddLine(r.Right, r.Y + tr, r.Right, r.Bottom - br);
            if (br > 0f) path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddLine(r.Right - br, r.Bottom, r.X + bl, r.Bottom);
            if (bl > 0f) path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.AddLine(r.X, r.Bottom - bl, r.X, r.Y + tl);
            path.CloseFigure();
            return path;
        }

        private static GraphicsPath BorderPath(RectangleF r, float radius, bool roundTop, bool roundBottom)
        {
            if (roundTop == roundBottom)
                return RoundedRectPath(r, radius, roundTop, roundBottom);

            float d = Math.Min(Math.Max(1f, radius * 2f), Math.Min(r.Width, r.Height));
            GraphicsPath path = new GraphicsPath();
            path.StartFigure();

            if (!roundTop && roundBottom)
            {
                path.AddLine(r.X, r.Y, r.X, r.Bottom - d);
                path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                path.AddLine(r.X + d, r.Bottom, r.Right - d, r.Bottom);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                path.AddLine(r.Right, r.Bottom - d, r.Right, r.Y);
            }
            else
            {
                path.AddLine(r.X, r.Bottom, r.X, r.Y + d);
                path.AddArc(r.X, r.Y, d, d, 180, 90);
                path.AddLine(r.X + d, r.Y, r.Right - d, r.Y);
                path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                path.AddLine(r.Right, r.Y + d, r.Right, r.Bottom);
            }

            return path;
        }

        private static GraphicsPath RoundedPath(RectangleF r, float radius)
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
    }
}
