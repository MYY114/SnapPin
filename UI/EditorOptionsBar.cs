using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace SnapPin
{
    internal enum EditorOptionsKind
    {
        None,
        Shape,
        Arrow,
        Pen,
        Marker,
        Mosaic,
        Eraser,
        Text
    }

    /// <summary>描边线型：实线 / 虚线 / 点线。</summary>
    internal enum StrokeStyle
    {
        Solid,
        Dash,
        Dot
    }

    /// <summary>主工具条下方的二级选项条，随当前工具切换内容。</summary>
    internal sealed class EditorOptionsBar : Control
    {
        public const int BarHeight = 40;
        public static int PreferredWidth => EditorToolbar.PreferredWidth;

        public static readonly string[] Palette =
        {
            "E53935", "FB8C00", "FDD835", "43A047", "00ACC1",
            "1E88E5", "8E24AA", "212121", "FFFFFF",
            "FFCDD2", "FFE0B2", "FFF9C4", "C8E6C9", "B2EBF2",
            "BBDEFB", "E1BEE7", "9E9E9E", "E0E0E0"
        };

        private static readonly Color[] Swatches = Array.ConvertAll(Palette, hex => ColorTranslator.FromHtml("#" + hex));
        private bool _fontsLoaded;
        private static readonly Color BarBack = Color.White;
        private static readonly Color BorderColor = Color.FromArgb(180, 193, 213);
        private static readonly Color Accent = UiTheme.Accent;
        private static readonly Color IconColor = UiTheme.Ink;
        private static readonly Color HoverBack = UiTheme.Surface;
        private static readonly Color PressedBack = Color.FromArgb(214, 218, 223);
        private static readonly Color SeparatorColor = UiTheme.Line;

        private const int ZoneColor = 100;
        private const int ZoneFill = 101;
        private const int ZoneWidth = 102;
        private const int ZoneDash = 103;
        private const int ZoneBold = 104;
        private const int ZoneItalic = 105;
        private const int ZoneTextFill = 106;
        private const int ZoneMarkerMode = 107;
        private const int ZonePenMode = 108;
        private const int ZoneBrushDot = 109;
        private const int ZoneTextOutline = 110;
        private const int ZoneEraserMode = 111;
        private const int ZoneShapeBase = 120;
        private const int ZoneArrowBase = 130;
        private const int ZonePaletteBase = 150;

        private EditorOptionsKind _kind = EditorOptionsKind.None;
        private EditorTool _shapeTool = EditorTool.Rect;
        private EditorTool _arrowTool = EditorTool.Arrow;
        private Color _ink = Color.FromArgb(0xE5, 0x39, 0x35);
        private int _width = 3;
        private StrokeStyle _strokeStyle = StrokeStyle.Solid;
        private bool _shapeFill;
        private bool _bold;
        private bool _italic;
        private bool _textFill;
        private bool _textOutline;
        private bool _markerBrushMode;
        private bool _penLineMode;
        private bool _eraserBoxMode;
        private bool _attachedTop;
        private string _fontFamily = "Microsoft YaHei UI";
        private float _fontSize = 22f;

        internal readonly OpacitySlider MarkerOpacity = new OpacitySlider
            { Alpha = OpacitySlider.DefaultMarkerAlpha, MinimumPercent = 1, Visible = false };

        private readonly ComboBox _fontBox;
        private readonly ComboBox _sizeBox;
        private readonly ToolTip _tip = new ToolTip();
        private int _hover = -1;
        private int _pressed = -1;
        private bool _sync;

        public event Action<EditorTool> ShapePicked;
        public event Action<EditorTool> ArrowPicked;
        public event Action<Color> ColorPicked;
        public event Action<int> WidthPicked;
        public event Action<bool> FillToggled;
        public event Action<StrokeStyle> StrokeStyleToggled;
        public event Action<bool> BoldToggled;
        public event Action<bool> ItalicToggled;
        public event Action<string> FontFamilyPicked;
        public event Action<float> FontSizePicked;
        public event Action<bool> TextFillToggled;
        public event Action<bool> TextOutlineToggled;
        public event Action<bool> MarkerBrushToggled;
        public event Action<bool> PenLineToggled;
        public event Action<bool> EraserBoxToggled;
        public event Action<int> WheelStep;

        public EditorOptionsBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = BarBack;
            Size = new Size(PreferredWidth, BarHeight);
            _tip.InitialDelay = 300;
            _tip.ReshowDelay = 180;
            _tip.AutoPopDelay = 5000;

            _fontBox = new ComboBox();
            _fontBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _fontBox.FlatStyle = FlatStyle.Flat;
            _fontBox.Font = new Font("Microsoft YaHei UI", 8.5f);
            _fontBox.IntegralHeight = false;
            _fontBox.DropDownHeight = 180;
            _fontBox.TabStop = false;
            _fontBox.Visible = false;
            _fontBox.SelectedIndexChanged += delegate
            {
                if (_sync || !(_fontBox.SelectedItem is string)) return;
                _fontFamily = (string)_fontBox.SelectedItem;
                if (FontFamilyPicked != null) FontFamilyPicked(_fontFamily);
            };

            _sizeBox = new ComboBox();
            _sizeBox.DropDownStyle = ComboBoxStyle.DropDown;
            _sizeBox.FlatStyle = FlatStyle.Flat;
            _sizeBox.Font = new Font("Microsoft YaHei UI", 8f);
            _sizeBox.IntegralHeight = false;
            _sizeBox.DropDownHeight = 180;
            _sizeBox.TabStop = false;
            _sizeBox.Visible = false;
            for (int i = 8; i <= 96; i += 2)
                _sizeBox.Items.Add(i.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture));
            _sizeBox.TextChanged += delegate
            {
                if (_sync) return;
                float value;
                if (float.TryParse(_sizeBox.Text, out value) && !float.IsNaN(value) && !float.IsInfinity(value))
                {
                    _fontSize = Math.Max(8f, Math.Min(96f, value));
                    if (FontSizePicked != null) FontSizePicked(_fontSize);
                }
            };

            _sizeBox.Leave += delegate { if (!Disposing && !_sync) SyncSizeBox(); };
            MarkerOpacity.SetBounds(177, 3, RectColor.Left - 186, BarHeight - 7);
            Controls.Add(MarkerOpacity);
            Controls.Add(_fontBox);
            Controls.Add(_sizeBox);
            UpdateRegion();
        }

        internal bool EditingValue => _fontBox.ContainsFocus || _sizeBox.ContainsFocus;
        internal bool AdjustingOpacity => MarkerOpacity.Focused;

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // 下拉列表打开时先让组合框处理。结束字号输入的回车不能同时复制截图。
            if (EditingValue && !_fontBox.DroppedDown && !_sizeBox.DroppedDown &&
                (keyData == Keys.Enter || keyData == Keys.Escape))
            {
                Focus();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        public EditorOptionsKind Kind
        {
            get { return _kind; }
            set
            {
                if (_kind == value) return;
                _kind = value;
                MarkerOpacity.Visible = value == EditorOptionsKind.Marker;
                _fontBox.Visible = value == EditorOptionsKind.Text;
                _sizeBox.Visible = value == EditorOptionsKind.Text;
                if (value == EditorOptionsKind.Text)
                {
                    LoadFonts();
                    SyncFontBox();
                    SyncSizeBox();
                }
                UpdateComboBounds();
                Invalidate();
            }
        }

        public EditorTool ShapeTool
        {
            get { return _shapeTool; }
            set { if (_shapeTool != value) { _shapeTool = value; Invalidate(); } }
        }

        public EditorTool ArrowTool
        {
            get { return _arrowTool; }
            set { if (_arrowTool != value) { _arrowTool = value; Invalidate(); } }
        }

        public Color Ink
        {
            get { return _ink; }
            set { if (_ink != value) { _ink = value; Invalidate(); } }
        }

        public int StrokeWidth
        {
            get { return _width; }
            set { if (_width != value) { _width = value; Invalidate(); } }
        }

        public StrokeStyle LineStyle
        {
            get { return _strokeStyle; }
            set { if (_strokeStyle != value) { _strokeStyle = value; Invalidate(); } }
        }

        public bool ShapeFill
        {
            get { return _shapeFill; }
            set { if (_shapeFill != value) { _shapeFill = value; Invalidate(); } }
        }

        public bool Bold
        {
            get { return _bold; }
            set { if (_bold != value) { _bold = value; Invalidate(); } }
        }

        public bool Italic
        {
            get { return _italic; }
            set { if (_italic != value) { _italic = value; Invalidate(); } }
        }

        public bool TextFill
        {
            get { return _textFill; }
            set { if (_textFill != value) { _textFill = value; Invalidate(); } }
        }

        public bool TextOutline
        {
            get { return _textOutline; }
            set { if (_textOutline != value) { _textOutline = value; Invalidate(); } }
        }

        public bool MarkerBrushMode
        {
            get { return _markerBrushMode; }
            set { if (_markerBrushMode != value) { _markerBrushMode = value; Invalidate(); } }
        }

        public bool PenLineMode
        {
            get { return _penLineMode; }
            set { if (_penLineMode != value) { _penLineMode = value; Invalidate(); } }
        }

        public bool EraserBoxMode
        {
            get { return _eraserBoxMode; }
            set { if (_eraserBoxMode != value) { _eraserBoxMode = value; Invalidate(); } }
        }

        /// <summary>与主工具条拼成同一个圆角容器时，顶部不再画独立边框。</summary>
        public bool AttachedTop
        {
            get { return _attachedTop; }
            set
            {
                if (_attachedTop == value) return;
                _attachedTop = value;
                UpdateRegion();
                Invalidate();
            }
        }

        public string FontFamilyName
        {
            get { return _fontFamily; }
            set
            {
                if (value == null || _fontFamily == value) return;
                _fontFamily = value;
                SyncFontBox();
                Invalidate();
            }
        }

        public float FontSize
        {
            get { return _fontSize; }
            set
            {
                float v = Math.Max(8f, Math.Min(96f, value));
                if (Math.Abs(_fontSize - v) < 0.01f) return;
                _fontSize = v;
                SyncSizeBox();
                Invalidate();
            }
        }

        // 仅在首次选择文字工具时枚举字体，普通截图不需要分配字体集合。
        private void LoadFonts()
        {
            if (_fontsLoaded) return;
            _fontBox.BeginUpdate();
            try
            {
                foreach (FontFamily family in FontFamily.Families)
                    using (family) _fontBox.Items.Add(family.Name);
                _fontsLoaded = true;
            }
            finally { _fontBox.EndUpdate(); }
        }

        private void SyncFontBox()
        {
            if (!_fontsLoaded) return;
            _sync = true;
            try
            {
                int index = _fontBox.Items.IndexOf(_fontFamily);
                if (index < 0)
                {
                    _fontBox.Items.Add(_fontFamily);
                    index = _fontBox.Items.Count - 1;
                }
                _fontBox.SelectedIndex = index;
            }
            finally
            {
                _sync = false;
            }
        }

        private void SyncSizeBox()
        {
            _sync = true;
            try
            {
                _sizeBox.Text = _fontSize.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture);
                _sizeBox.Select(0, 0);
            }
            finally { _sync = false; }
        }

        private void UpdateComboBounds()
        {
            if (_fontBox == null || _sizeBox == null) return;
            _fontBox.Bounds = new Rectangle(119, 8, 126, 25);
            _sizeBox.Bounds = new Rectangle(251, 8, 55, 25);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateRegion();
            UpdateComboBounds();
        }

        private void UpdateRegion()
        {
            using (GraphicsPath path = UiTheme.ToolbarPath(
                new RectangleF(0, 0, Width, Height), 9f, !_attachedTop, true))
                Region = new Region(path);
        }

        private Rectangle RectDot { get { return new Rectangle(6, 0, 28, Height); } }
        private Rectangle RectColor { get { return new Rectangle(RectPalette.X - 33, 0, 33, Height); } }
        private Rectangle RectFill { get { return new Rectangle(33, 0, 33, Height); } }
        private Rectangle RectShape(int i) { return new Rectangle(66 + i * 30, 0, 30, Height); }
        private Rectangle RectArrow(int i) { return new Rectangle(66 + i * 33, 0, 33, Height); }
        private Rectangle RectWidth { get { return new Rectangle(33, 0, 33, Height); } }
        private Rectangle RectDash
        {
            get
            {
                if (_kind == EditorOptionsKind.Shape)
                    return new Rectangle(216, 0, 33, Height);
                if (_kind == EditorOptionsKind.Marker || _kind == EditorOptionsKind.Pen || _kind == EditorOptionsKind.Eraser)
                    return new Rectangle(99, 0, 33, Height);
                if (_kind == EditorOptionsKind.Arrow)
                    return new Rectangle(198, 0, 33, Height);
                return new Rectangle(66, 0, 33, Height);
            }
        }
        private Rectangle RectMarkerMode { get { return new Rectangle(66, 0, 33, Height); } }
        private Rectangle RectPenMode { get { return new Rectangle(66, 0, 33, Height); } }
        private Rectangle RectEraserMode { get { return new Rectangle(66, 0, 33, Height); } }
        private Rectangle RectBold { get { return new Rectangle(36, 0, 25, Height); } }
        private Rectangle RectItalic { get { return new Rectangle(61, 0, 25, Height); } }
        private Rectangle RectTextFill { get { return new Rectangle(86, 0, 25, Height); } }
        private Rectangle RectTextOutline { get { return new Rectangle(311, 0, 33, Height); } }

        private Rectangle RectPalette => new Rectangle(Width - 189, 0, 180, Height);

        private Rectangle SwatchRect(int i)
        {
            return new Rectangle(RectPalette.X + (i % 9) * 20, 2 + (i / 9) * 17, 20, 17);
        }

        private int ZoneAt(Point p)
        {
            if (_kind != EditorOptionsKind.None && RectDot.Contains(p))
                return ZoneBrushDot;
            if (RectColor.Contains(p)) return ZoneColor;
            if (_kind == EditorOptionsKind.Shape)
            {
                if (RectFill.Contains(p)) return ZoneFill;
                for (int i = 0; i < 5; i++)
                    if (RectShape(i).Contains(p)) return ZoneShapeBase + i;
                if (RectDash.Contains(p)) return ZoneDash;
            }
            else if (_kind == EditorOptionsKind.Arrow)
            {
                if (RectWidth.Contains(p)) return ZoneWidth;
                for (int i = 0; i < 4; i++)
                    if (RectArrow(i).Contains(p)) return ZoneArrowBase + i;
                if (RectDash.Contains(p)) return ZoneDash;
            }
            else if (_kind == EditorOptionsKind.Text)
            {
                if (RectBold.Contains(p)) return ZoneBold;
                if (RectItalic.Contains(p)) return ZoneItalic;
                if (RectTextFill.Contains(p)) return ZoneTextFill;
                if (RectTextOutline.Contains(p)) return ZoneTextOutline;
            }
            else if (_kind == EditorOptionsKind.Marker)
            {
                if (RectWidth.Contains(p)) return ZoneWidth;
                if (RectMarkerMode.Contains(p)) return ZoneMarkerMode;
                if (RectDash.Contains(p)) return ZoneDash;
            }
            else if (_kind == EditorOptionsKind.Pen)
            {
                if (RectWidth.Contains(p)) return ZoneWidth;
                if (RectPenMode.Contains(p)) return ZonePenMode;
                if (RectDash.Contains(p)) return ZoneDash;
            }
            else if (_kind == EditorOptionsKind.Eraser)
            {
                if (RectWidth.Contains(p)) return ZoneWidth;
                if (RectEraserMode.Contains(p)) return ZoneEraserMode;
                if (RectDash.Contains(p)) return ZoneDash;
            }
            else if (_kind != EditorOptionsKind.None)
            {
                if (RectWidth.Contains(p)) return ZoneWidth;
                if (RectDash.Contains(p)) return ZoneDash;
            }

            Rectangle palette = RectPalette;
            if (palette.Contains(p))
            {
                for (int i = 0; i < Palette.Length; i++)
                    if (SwatchRect(i).Contains(p)) return ZonePaletteBase + i;
            }
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            RectangleF chrome = new RectangleF(0, 0, Width - 1, Height - 1);
            using (GraphicsPath fillPath = UiTheme.ToolbarPath(chrome, 9f, !_attachedTop, true))
            using (SolidBrush fill = new SolidBrush(BarBack))
                g.FillPath(fill, fillPath);

            using (GraphicsPath borderPath = UiTheme.ToolbarPath(chrome, 9f, !_attachedTop, true, true))
            using (Pen border = new Pen(BorderColor, 1f))
                g.DrawPath(border, borderPath);

            if (_attachedTop)
                using (var line = new Pen(UiTheme.Line)) g.DrawLine(line, 10, 0, Width - 10, 0);
            var buttonState = g.Save();
            g.TranslateTransform(0, 3);
            DrawBrushDot(g, RectDot);
            DrawColorButton(g, RectColor);
            if (_kind == EditorOptionsKind.Shape)
            {
                DrawToggle(g, RectFill, _shapeFill, "填充");
                for (int i = 0; i < 5; i++)
                    DrawShapeButton(g, RectShape(i), i, _shapeTool);
                DrawDashButton(g, RectDash);
            }
            else if (_kind == EditorOptionsKind.Arrow)
            {
                DrawWidthButton(g, RectWidth);
                DrawArrowButton(g, RectArrow(0), 0);
                DrawArrowButton(g, RectArrow(1), 1);
                DrawArrowButton(g, RectArrow(2), 2);
                DrawArrowButton(g, RectArrow(3), 3);
                DrawDashButton(g, RectDash);
            }
            else if (_kind == EditorOptionsKind.Text)
            {
                DrawTextToggle(g, RectBold, "B", _bold, FontStyle.Bold, false);
                DrawTextToggle(g, RectItalic, "I", _italic, FontStyle.Italic, true);
                DrawTextToggle(g, RectTextFill, "A", _textFill, FontStyle.Bold, false);
                DrawTextOutlineButton(g, RectTextOutline);
            }
            else if (_kind == EditorOptionsKind.Marker)
            {
                DrawWidthButton(g, RectWidth);
                DrawMarkerModeButton(g, RectMarkerMode);
                DrawDashButton(g, RectDash);
            }
            else if (_kind == EditorOptionsKind.Pen)
            {
                DrawWidthButton(g, RectWidth);
                DrawPenModeButton(g, RectPenMode);
                DrawDashButton(g, RectDash);
            }
            else if (_kind == EditorOptionsKind.Eraser)
            {
                DrawWidthButton(g, RectWidth);
                DrawEraserModeButton(g, RectEraserMode);
                DrawDashButton(g, RectDash);
            }
            else if (_kind != EditorOptionsKind.None)
            {
                DrawWidthButton(g, RectWidth);
                DrawDashButton(g, RectDash);
            }

            g.Restore(buttonState);
            if (_kind != EditorOptionsKind.Text)
            {
                var bounds = new Rectangle(RectDash.Right + 5, 0, RectColor.Left - RectDash.Right - 8, Height);
                if (bounds.Width > 54)
                    TextRenderer.DrawText(g, _width + " px", Font, bounds, UiTheme.Muted,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            }
            DrawPalette(g);
            DrawSeparators(g);
        }

        private void DrawBrushDot(Graphics g, Rectangle r)
        {
            FillActive(g, Inset(r));

            int value;
            int d;
            if (_kind == EditorOptionsKind.Text)
            {
                value = (int)Math.Round(_fontSize);
                int min = 8;
                int max = 96;
                float t = (float)(value - min) / Math.Max(1, max - min);
                if (t < 0f) t = 0f;
                if (t > 1f) t = 1f;
                d = 5 + (int)Math.Round(t * 13f);
            }
            else
            {
                value = _width;
                d = Math.Min(18, 4 + value);
            }

            int cx = r.X + r.Width / 2;
            int cy = r.Y + r.Height / 2 - 3;

            using (SolidBrush dot = new SolidBrush(Color.White))
                g.FillEllipse(dot, cx - d / 2, cy - d / 2, d, d);
            using (Pen edge = new Pen(Color.FromArgb(90, 255, 255, 255), 1f))
                g.DrawEllipse(edge, cx - d / 2, cy - d / 2, d, d);
        }

        private void DrawColorButton(Graphics g, Rectangle r)
        {
            Rectangle swatch = new Rectangle(r.X + 6, r.Y + 8, 17, 17);
            using (SolidBrush br = new SolidBrush(_ink))
                g.FillEllipse(br, swatch);
            using (Pen p = new Pen(Color.FromArgb(120, 0, 0, 0), 1f))
                g.DrawEllipse(p, swatch);
            using (SolidBrush dot = new SolidBrush(Color.FromArgb(0, 200, 120)))
                g.FillEllipse(dot, r.X + 19, r.Y + 21, 5, 5);
            using (Pen p = new Pen(Color.FromArgb(130, 0, 90, 50), 1f))
                g.DrawEllipse(p, r.X + 19, r.Y + 21, 5, 5);
        }

        private void DrawToggle(Graphics g, Rectangle r, bool active, string tip)
        {
            Rectangle box = Inset(r);
            if (active)
                FillActive(g, box);
            else if (_hover == ZoneFill)
                FillHover(g, box);

            // 填充直接用当前边框色，图标也画成同色实心方块；关闭时只留空心框。
            Rectangle icon = new Rectangle(r.X + 9, r.Y + 10, 15, 14);
            if (active)
            {
                using (SolidBrush fill = new SolidBrush(_ink))
                    g.FillRectangle(fill, icon);
            }
            using (Pen p = new Pen(active ? Color.White : IconColor, 1.2f))
                g.DrawRectangle(p, icon);
        }

        private void DrawShapeButton(Graphics g, Rectangle r, int index, EditorTool selected)
        {
            EditorTool tool = ShapeAt(index);
            bool active = selected == tool;
            Rectangle box = Inset(r);
            if (active) FillActive(g, box);
            else if (_hover == ZoneShapeBase + index) FillHover(g, box);

            Color c = active ? Color.White : IconColor;
            using (Pen p = new Pen(c, 1.4f))
            {
                p.LineJoin = LineJoin.Round;
                float x = r.X + 8.5f, y = r.Y + 10.5f, w = 16f, h = 11.5f;
                if (index == 0)
                {
                    using (GraphicsPath path = RoundedPath(new RectangleF(x, y, w, h), 1.2f))
                        g.DrawPath(p, path);
                }
                else if (index == 1) g.DrawEllipse(p, x, y + 0.5f, 15f, 11f);
                else if (index == 2)
                {
                    using (GraphicsPath path = RoundedPath(new RectangleF(x, y, w, h), 3.2f))
                        g.DrawPath(p, path);
                }
                else if (index == 3) g.DrawLine(p, x, y + h, x + w, y);
                else if (index == 4)
                {
                    Rectangle circle = new Rectangle(r.X + 6, r.Y + 8, 17, 17);
                    g.DrawEllipse(p, circle);
                    using (Font f = new Font("Arial", 8.5f, FontStyle.Bold))
                    using (StringFormat sf = new StringFormat())
                    {
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        using (SolidBrush b = new SolidBrush(c))
                            g.DrawString("1", f, b, circle, sf);
                    }
                }
            }
        }

        private void DrawArrowButton(Graphics g, Rectangle r, int mode)
        {
            EditorTool target = mode == 1 ? EditorTool.DoubleArrow :
                                mode == 2 ? EditorTool.ReverseArrow :
                                mode == 3 ? EditorTool.CurvedArrow : EditorTool.Arrow;
            bool active = _arrowTool == target;
            Rectangle box = Inset(r);
            if (active) FillActive(g, box);
            else if (_hover == ZoneArrowBase + mode) FillHover(g, box);

            Color c = active ? Color.White : IconColor;
            using (Pen p = new Pen(c, 1.4f))
            {
                if (mode == 3)
                {
                    PointF start = new PointF(r.X + 8, r.Y + 22);
                    PointF c1 = new PointF(r.X + 8, r.Y + 12);
                    PointF c2 = new PointF(r.X + 18, r.Y + 11);
                    PointF end = new PointF(r.X + 24, r.Y + 13);
                    using (GraphicsPath path = new GraphicsPath())
                    {
                        path.AddBezier(start, c1, c2, end);
                        g.DrawPath(p, path);
                    }
                    DrawHead(g, p, end, (float)Math.Atan2(end.Y - c2.Y, end.X - c2.X), 6f);
                }
                else
                {
                    g.DrawLine(p, r.X + 8, r.Y + 22, r.X + 22, r.Y + 11);
                    if (mode != 2) DrawHead(g, p, new PointF(r.X + 23, r.Y + 10), -0.7f, 6f);
                    if (mode == 1) DrawHead(g, p, new PointF(r.X + 8, r.Y + 22), 2.44f, 6f);
                    if (mode == 2) DrawHead(g, p, new PointF(r.X + 7, r.Y + 23), 2.44f, 6f);
                }
            }
        }

        private static void DrawHead(Graphics g, Pen p, PointF tip, float angle)
        {
            DrawHead(g, p, tip, angle, 7f);
        }

        private static void DrawHead(Graphics g, Pen p, PointF tip, float angle, float len)
        {
            float spread = .42f;
            PointF a = new PointF((float)(tip.X - len * Math.Cos(angle - spread)),
                                  (float)(tip.Y - len * Math.Sin(angle - spread)));
            PointF b = new PointF((float)(tip.X - len * Math.Cos(angle + spread)),
                                  (float)(tip.Y - len * Math.Sin(angle + spread)));
            using (SolidBrush br = new SolidBrush(p.Color))
                g.FillPolygon(br, new PointF[] { tip, a, b });
        }

        private void DrawWidthButton(Graphics g, Rectangle r)
        {
            Rectangle box = Inset(r);
            if (_hover == ZoneWidth) FillHover(g, box);
            int thickness = Math.Max(1, Math.Min(8, _width));
            using (Pen p = new Pen(_ink, thickness))
                g.DrawLine(p, r.X + 7, r.Y + 17, r.X + 22, r.Y + 17);
            DrawChevron(g, r.X + 24, r.Y + 15, _hover == ZoneWidth);
        }

        private void DrawDashButton(Graphics g, Rectangle r)
        {
            bool active = _strokeStyle != StrokeStyle.Solid;
            Rectangle box = Inset(r);
            if (active) FillActive(g, box);
            else if (_hover == ZoneDash) FillHover(g, box);
            Color c = active ? Color.White : IconColor;
            using (Pen p = new Pen(c, 1.5f))
            {
                p.DashCap = DashCap.Round;
                if (_strokeStyle == StrokeStyle.Dash) p.DashStyle = DashStyle.Dash;
                else if (_strokeStyle == StrokeStyle.Dot) p.DashStyle = DashStyle.Dot;
                g.DrawLine(p, r.X + 6, r.Y + 17, r.X + 26, r.Y + 17);
            }
        }

        private void DrawMarkerModeButton(Graphics g, Rectangle r)
        {
            DrawModeButton(g, r, !_markerBrushMode, _markerBrushMode, ZoneMarkerMode);
        }

        private void DrawPenModeButton(Graphics g, Rectangle r)
        {
            DrawModeButton(g, r, _penLineMode, _penLineMode, ZonePenMode);
        }

        private void DrawEraserModeButton(Graphics g, Rectangle r)
        {
            Rectangle box = Inset(r);
            if (_eraserBoxMode) FillActive(g, box);
            else if (_hover == ZoneEraserMode) FillHover(g, box);
            Color c = _eraserBoxMode ? Color.White : IconColor;

            using (Pen p = new Pen(c, 1.4f))
            {
                if (_eraserBoxMode)
                {
                    // 选框模式：一个虚线框，里面画一块橡皮。
                    p.DashStyle = DashStyle.Dash;
                    p.DashCap = DashCap.Round;
                    g.DrawRectangle(p, r.X + 6, r.Y + 8, 21, 18);

                    p.DashStyle = DashStyle.Solid;
                    using (SolidBrush b = new SolidBrush(c))
                        g.FillPolygon(b, new PointF[]
                        {
                            new PointF(r.X + 12, r.Y + 20),
                            new PointF(r.X + 17, r.Y + 14),
                            new PointF(r.X + 22, r.Y + 17),
                            new PointF(r.X + 17, r.Y + 23)
                        });
                }
                else
                {
                    // 画笔模式：斜放的橡皮 + 几粒碎屑。
                    g.DrawPolygon(p, new PointF[]
                    {
                        new PointF(r.X + 8, r.Y + 22),
                        new PointF(r.X + 15, r.Y + 11),
                        new PointF(r.X + 24, r.Y + 17),
                        new PointF(r.X + 17, r.Y + 27)
                    });
                    g.DrawLine(p, r.X + 11.5f, r.Y + 16.5f, r.X + 20.5f, r.Y + 22.5f);
                }
            }
        }

        private void DrawModeButton(Graphics g, Rectangle r, bool lineMode, bool active, int zone)
        {
            Rectangle box = Inset(r);
            if (active) FillActive(g, box);
            else if (_hover == zone) FillHover(g, box);
            Color c = active ? Color.White : IconColor;

            using (Pen p = new Pen(c, 1.5f))
            {
                p.LineJoin = LineJoin.Round;
                if (lineMode)
                {
                    // 折线模式：两段折线 + 三个锚点。
                    g.DrawLine(p, r.X + 7, r.Y + 22, r.X + 16, r.Y + 10);
                    g.DrawLine(p, r.X + 16, r.Y + 10, r.X + 25, r.Y + 20);
                    using (SolidBrush b = new SolidBrush(c))
                    {
                        g.FillEllipse(b, r.X + 5, r.Y + 20, 4, 4);
                        g.FillEllipse(b, r.X + 14, r.Y + 8, 4, 4);
                        g.FillEllipse(b, r.X + 23, r.Y + 18, 4, 4);
                    }
                }
                else
                {
                    // 自由画笔模式：一条连续的手绘曲线。
                    using (GraphicsPath path = new GraphicsPath())
                    {
                        path.AddBezier(r.X + 6, r.Y + 22, r.X + 10, r.Y + 10,
                            r.X + 15, r.Y + 25, r.X + 23, r.Y + 12);
                        p.Width = 1.8f;
                        g.DrawPath(p, path);
                    }
                    g.DrawLine(p, r.X + 22, r.Y + 13, r.X + 25, r.Y + 9);
                }
            }
        }

        private void DrawTextToggle(Graphics g, Rectangle r, string text, bool active, FontStyle style, bool italic)
        {
            Rectangle box = Inset(r);
            if (active) FillActive(g, box);
            else if (_hover == ZoneBold && text == "B") FillHover(g, box);
            else if (_hover == ZoneItalic && text == "I") FillHover(g, box);
            else if (_hover == ZoneTextFill && text == "A") FillHover(g, box);

            int tx = r.Width <= 20 ? r.X + 5 : r.X + 8;
            using (Font f = new Font("Arial", 13f, style, GraphicsUnit.Pixel))
            using (SolidBrush b = new SolidBrush(active ? Color.White : IconColor))
                g.DrawString(text, f, b, tx, r.Y + 8);
            if (text == "A")
            {
                using (Pen p = new Pen(active ? Color.White : IconColor, 2f))
                    g.DrawLine(p, r.X + 6, r.Y + 25, r.X + 14, r.Y + 25);
            }
        }

        private void DrawTextOutlineButton(Graphics g, Rectangle r)
        {
            Rectangle box = Inset(r);
            if (_textOutline) FillActive(g, box);
            else if (_hover == ZoneTextOutline) FillHover(g, box);

            Color c = _textOutline ? Color.White : IconColor;
            Rectangle frame = new Rectangle(r.X + 7, r.Y + 8, 19, 18);
            using (Pen p = new Pen(c, 1.2f))
                g.DrawRectangle(p, frame);
            using (Font f = new Font("Arial", 10.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush b = new SolidBrush(c))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString("A", f, b, frame, sf);
            }
        }

        private void DrawPalette(Graphics g)
        {
            for (int i = 0; i < Swatches.Length; i++)
            {
                var hit = SwatchRect(i);
                var r = new Rectangle(hit.X + 4, hit.Y + 3, 12, 12);
                using (var brush = new SolidBrush(Swatches[i])) g.FillEllipse(brush, r);
                using (var edge = new Pen(Color.FromArgb(45, 0, 0, 0))) g.DrawEllipse(edge, r);
                if (Swatches[i].ToArgb() == _ink.ToArgb() || _hover == ZonePaletteBase + i)
                    using (var ring = new Pen(Swatches[i].ToArgb() == _ink.ToArgb() ? Accent : UiTheme.Muted, 1.3f))
                        g.DrawEllipse(ring, Rectangle.Inflate(r, 2, 2));
            }
        }

        private void DrawSeparators(Graphics g)
        {
            using (var p = new Pen(SeparatorColor))
            {
                int x = _kind == EditorOptionsKind.Text ? 114 : 66;
                g.DrawLine(p, x, 10, x, Height - 10);
                g.DrawLine(p, RectColor.Left - 3, 10, RectColor.Left - 3, Height - 10);
            }
        }

        private static Rectangle Inset(Rectangle r)
        {
            return new Rectangle(r.X + 2, 3, r.Width - 4, r.Height - 12);
        }

        private static void FillActive(Graphics g, Rectangle r)
        {
            using (GraphicsPath path = RoundedPath(new RectangleF(r.X, r.Y, r.Width, r.Height), 5f))
            using (SolidBrush b = new SolidBrush(Accent))
                g.FillPath(b, path);
        }

        private static void FillHover(Graphics g, Rectangle r)
        {
            using (GraphicsPath path = RoundedPath(new RectangleF(r.X, r.Y, r.Width, r.Height), 5f))
            using (SolidBrush b = new SolidBrush(HoverBack))
                g.FillPath(b, path);
        }

        private static void FillPressed(Graphics g, Rectangle r)
        {
            using (GraphicsPath path = RoundedPath(new RectangleF(r.X, r.Y, r.Width, r.Height), 5f))
            using (SolidBrush b = new SolidBrush(PressedBack))
                g.FillPath(b, path);
        }

        private static void DrawChevron(Graphics g, int x, int y, bool dark)
        {
            Color c = dark ? Color.White : Color.FromArgb(130, 0, 0, 0);
            using (Pen p = new Pen(c, 1f))
            {
                g.DrawLine(p, x, y, x + 4, y + 4);
                g.DrawLine(p, x + 4, y + 4, x + 8, y);
            }
        }

        private static EditorTool ShapeAt(int index)
        {
            switch (index)
            {
                case 0: return EditorTool.Rect;
                case 1: return EditorTool.Ellipse;
                case 2: return EditorTool.RoundRect;
                case 3: return EditorTool.Line;
                default: return EditorTool.Number;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int zone = ZoneAt(e.Location);
            if (zone != _hover)
            {
                _hover = zone;
                string text = TipFor(zone);
                _tip.SetToolTip(this, text);
                Cursor = zone >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = -1;
            _pressed = -1;
            _tip.SetToolTip(this, "");
            Cursor = Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left) return;
            _pressed = ZoneAt(e.Location);
            if (_pressed >= 0)
            {
                Capture = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int zone = ZoneAt(e.Location);
            int pressed = _pressed;
            _pressed = -1;
            Capture = false;
            Invalidate();
            if (pressed < 0 || pressed != zone) return;

            if (zone == ZoneColor)
            {
                using (ColorDialog dlg = new ColorDialog())
                {
                    dlg.Color = _ink;
                    dlg.FullOpen = true;
                    dlg.AnyColor = true;
                    if (dlg.ShowDialog(this) == DialogResult.OK && ColorPicked != null)
                        ColorPicked(dlg.Color);
                }
            }
            else if (zone == ZoneFill)
            {
                if (FillToggled != null) FillToggled(!_shapeFill);
            }
            else if (zone == ZoneBrushDot)
            {
                if (_kind == EditorOptionsKind.Text)
                {
                    _sizeBox.Focus();
                    _sizeBox.DroppedDown = true;
                }
                else ShowWidthMenu(RectDot);
            }
            else if (zone == ZoneWidth)
            {
                ShowWidthMenu(RectWidth);
            }
            else if (zone == ZoneDash)
            {
                StrokeStyle next = (StrokeStyle)(((int)_strokeStyle + 1) % 3);
                if (StrokeStyleToggled != null) StrokeStyleToggled(next);
            }
            else if (zone == ZoneMarkerMode)
            {
                if (MarkerBrushToggled != null) MarkerBrushToggled(!_markerBrushMode);
            }
            else if (zone == ZonePenMode)
            {
                if (PenLineToggled != null) PenLineToggled(!_penLineMode);
            }
            else if (zone == ZoneEraserMode)
            {
                if (EraserBoxToggled != null) EraserBoxToggled(!_eraserBoxMode);
            }
            else if (zone == ZoneBold)
            {
                if (BoldToggled != null) BoldToggled(!_bold);
            }
            else if (zone == ZoneItalic)
            {
                if (ItalicToggled != null) ItalicToggled(!_italic);
            }
            else if (zone == ZoneTextFill)
            {
                if (TextFillToggled != null) TextFillToggled(!_textFill);
            }
            else if (zone == ZoneTextOutline)
            {
                if (TextOutlineToggled != null) TextOutlineToggled(!_textOutline);
            }
            else if (zone >= ZoneShapeBase && zone < ZoneShapeBase + 5)
            {
                if (ShapePicked != null) ShapePicked(ShapeAt(zone - ZoneShapeBase));
            }
            else if (zone >= ZoneArrowBase && zone < ZoneArrowBase + 4)
            {
                if (ArrowPicked != null)
                {
                    int index = zone - ZoneArrowBase;
                    ArrowPicked(index == 0 ? EditorTool.Arrow :
                        index == 1 ? EditorTool.DoubleArrow :
                        index == 2 ? EditorTool.ReverseArrow : EditorTool.CurvedArrow);
                }
            }
            else if (zone >= ZonePaletteBase && zone < ZonePaletteBase + Palette.Length)
            {
                if (ColorPicked != null)
                    ColorPicked(Swatches[zone - ZonePaletteBase]);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (WheelStep != null) WheelStep(e.Delta > 0 ? 1 : -1);
        }

        private void ShowWidthMenu(Rectangle anchor)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = new Font("Microsoft YaHei UI", 9f);
            foreach (int width in new int[] { 1, 2, 3, 4, 6, 8, 12, 16 })
            {
                ToolStripMenuItem item = new ToolStripMenuItem(width + " px");
                item.Checked = width == _width;
                item.Tag = width;
                item.Click += delegate(object s, EventArgs a)
                {
                    if (WidthPicked != null) WidthPicked((int)((ToolStripMenuItem)s).Tag);
                };
                menu.Items.Add(item);
            }
            menu.Closed += delegate { menu.Dispose(); };
            menu.Show(this, new Point(anchor.Left, anchor.Bottom));
        }

        private string TipFor(int zone)
        {
            if (zone == ZoneColor) return "更多颜色";
            if (zone == ZoneBrushDot) return _kind == EditorOptionsKind.Text ? "选择字号" : "选择线宽";
            if (zone == ZoneFill) return "填充形状";
            if (zone == ZoneWidth) return "笔刷 / 线宽（滚轮也能调）";
            if (zone == ZoneDash) return "线型：实线 / 虚线 / 点线（点击循环）";
            if (zone == ZoneMarkerMode)
                return _markerBrushMode ? "当前：画笔模式（点击切换为折线）" : "当前：折线模式（点击切换为画笔）";
            if (zone == ZonePenMode)
                return _penLineMode ? "当前：折线模式（点击切换为自由画笔）" : "当前：自由画笔（点击切换为折线）";
            if (zone == ZoneEraserMode)
                return _eraserBoxMode ? "当前：选框擦除（拖出一个框，框内被擦掉）" : "当前：画笔擦除（点击切换为选框擦除）";
            if (zone == ZoneBold) return "文字加粗";
            if (zone == ZoneItalic) return "文字斜体";
            if (zone == ZoneTextFill) return "文字底色";
            if (zone == ZoneTextOutline) return "文字描边（白边 / 黑边自动反差）";
            if (zone >= ZoneShapeBase && zone < ZoneShapeBase + 5)
                return new[] { "矩形", "椭圆", "圆角矩形", "直线", "序号" }[zone - ZoneShapeBase];
            if (zone >= ZoneArrowBase && zone < ZoneArrowBase + 4)
                return zone == ZoneArrowBase ? "单向箭头" :
                    zone == ZoneArrowBase + 1 ? "双向箭头" :
                    zone == ZoneArrowBase + 2 ? "反向箭头" : "曲线箭头";
            if (zone >= ZonePaletteBase && zone < ZonePaletteBase + Palette.Length) return "#" + Palette[zone - ZonePaletteBase];
            return "";
        }

        private static GraphicsPath RoundedPath(RectangleF r, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (r.Width < 1f || r.Height < 1f)
            {
                path.AddRectangle(r);
                return path;
            }
            float d = Math.Min(Math.Max(1f, radius * 2f), Math.Min(r.Width, r.Height));
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tip.Dispose();
                _fontBox.Dispose();
                _sizeBox.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
