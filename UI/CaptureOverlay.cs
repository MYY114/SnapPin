using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace SnapPin
{
    internal enum CaptureMode
    {
        Rect,
        Scroll
    }

    /// <summary>全屏冻结画面上的选区遮罩，带放大镜、尺寸提示和八向手柄。</summary>
    internal sealed class CaptureOverlay : Form
    {
        private static readonly Color Accent = Color.FromArgb(30, 136, 229);

        private readonly Bitmap _screen;
        private readonly Rectangle _screenBounds;
        private readonly CaptureMode _mode;
        private readonly Rectangle _presetSelection;

        private Rectangle _sel = Rectangle.Empty;
        private Point _anchor;
        private Point _cursor;
        private bool _dragging;
        private bool _moving;
        private bool _resizing;
        private int _handle = -1;
        private Rectangle _dragRect;
        private Point _dragPoint;

        private IntPtr _hoverWnd;
        private Rectangle _hoverRect = Rectangle.Empty;
        private string _hoverTitle = "";
        private Rectangle _pendingHover = Rectangle.Empty;
        private Point _pendingPoint;

        // ── 内嵌标注（不弹独立编辑器）──
        private Bitmap _work;
        private Bitmap _base;
        private bool _editing;
        private EditorTool _tool = EditorTool.Rect;
        private EditorTool _shapeTool = EditorTool.Rect;
        private EditorTool _arrowTool = EditorTool.Arrow;
        private Color _ink = Color.FromArgb(0xE5, 0x39, 0x35);
        private int _width = 3;
        private StrokeStyle _shapeStroke = StrokeStyle.Solid;
        private StrokeStyle _arrowStroke = StrokeStyle.Solid;
        private StrokeStyle _markerStroke = StrokeStyle.Solid;
        private StrokeStyle _penStroke = StrokeStyle.Solid;
        private readonly Dictionary<EditorTool, Color> _inkByTool = new Dictionary<EditorTool, Color>();
        private EditorTool _inkTool = EditorTool.Rect;
        private EditorTool _eyedropperReturnTool = EditorTool.Mouse;
        private EditorTool _eyedropperTargetTool = EditorTool.Rect;
        private ColorPickerForm _colorPicker;
        private IntPtr _editorKeyHook;
        private NativeMethods.LowLevelKeyboardProc _editorKeyHookProc;
        private bool _editorKeyHookHeld;
        internal static CaptureOverlay Active;
        private bool _shapeFill;
        private bool _textFill;
        private bool _textOutline;
        private bool _textBold;
        private bool _textItalic;
        private string _fontFamily = "Microsoft YaHei UI";
        private float _fontSize = 22f;
        private bool _drawingEdit;
        private bool _editResizing;
        private int _editResizeHandle = -1;
        private Rectangle _editResizeSourceSel;
        private Bitmap _editResizeSourceWork;
        private Point _editResizePoint;
        private bool _chromePanelWasVisible;
        private bool _chromePanelButtonWasVisible;
        private bool _selDragging;
        private Point _selDragPoint;
        private Rectangle _selDragStartRect;
        private Rectangle _selDragStartScreenRect;
        private bool _cursorActive;
        private Point _p1;
        private Point _p2;
        private Point _last;
        private int _numberNext = 1;
        private bool _markerBrushMode;
        private bool _markerLineActive;
        private bool _markerLineStarted;
        private bool _markerLineDragStarted;
        private Point _markerLineAnchor;
        private Point _markerLineCurrent;
        private Point _markerLineDragLast;
        private bool _arrowPending;
        private bool _arrowGesture;
        private Point _arrowAnchor;
        private Point _arrowCurrent;
        private bool _curveAdjusting;
        private float _curveBend = 0.34f;
        private bool _penLineMode;
        private bool _eraserBoxMode;
        private bool _penLineActive;
        private bool _penLineStarted;
        private Point _penLineAnchor;
        private Point _penLineCurrent;
        private bool _shiftLineActive;
        private Point _shiftLineAnchor;
        private Point _shiftLineCurrent;
        private bool _markerLineShiftStarted;
        private Bitmap _markerLayer;
        private readonly List<Bitmap> _editUndo = new List<Bitmap>();
        private readonly List<Bitmap> _editRedo = new List<Bitmap>();
        private readonly List<List<GroupSnapshot>> _editUndoLayers = new List<List<GroupSnapshot>>();
        private readonly List<List<GroupSnapshot>> _editRedoLayers = new List<List<GroupSnapshot>>();
        private readonly List<AnnotLayer> _layers = new List<AnnotLayer>();
        private readonly List<LayerGroup> _groups = new List<LayerGroup>();
        private LayerGroup _activeGroup;
        private LayerGroup _selectedGroup;
        private int _groupSeq;
        private Bitmap _actionBefore;
        private EditorTool _actionTool;
        private int _layerSeq;
        private AnnotLayer _selectedLayer;
        private bool _layerDragging;
        private Point _layerDragPoint;
        private Rectangle _layerDragStartBounds;
        private bool _layerResizing;
        private int _layerResizeHandle;
        private Point _layerResizePoint;
        private Rectangle _layerResizeStartBounds;
        private bool _layerRotating;
        private float _layerRotateStartAngle;
        private float _layerRotatePointerStart;
        private PointF _layerRotateCenter;
        private LayerPanel _layerPanel;
        private LayerPanelToggleButton _layerPanelButton;
        private readonly List<LayerRowTarget> _layerRowTargets = new List<LayerRowTarget>();
        private EditorToolbar _toolbar;
        private EditorOptionsBar _optionsBar;
        private TextBox _textInput;
        private Point _textPos;
        private Timer _caretTimer;
        private bool _caretOn = true;
        private ContextMenuStrip _optionsMenu;
        public string ResultMessage { get; private set; }

        private static readonly string[] EditPalette =
        {
            "E53935", "FB8C00", "FDD835", "43A047", "00ACC1",
            "1E88E5", "8E24AA", "212121", "FFFFFF",
            "FFCDD2", "FFE0B2", "FFF9C4", "C8E6C9", "B2EBF2",
            "BBDEFB", "E1BEE7", "9E9E9E", "E0E0E0"
        };

        private sealed class WinEntry
        {
            public IntPtr Handle;
            public Rectangle Rect;
            public string Title;
        }

        private sealed class AnnotLayer
        {
            public string Name;
            public Bitmap Content;
            public Rectangle Bounds;
            public bool Visible = true;
            public bool Locked;
            public float Angle;
            public LayerGroup Group;
            public EditorTool Tool;
            public Color InkColor = Color.Empty;
            public Color ForegroundColor = Color.Empty;

            // 文字图层的可编辑源数据；其它工具图层这些字段为空。
            public string TextContent;
            public string TextFontFamily;
            public float TextFontSize;
            public bool TextBold;
            public bool TextItalic;
            public bool TextFill;
            public bool TextOutline;
            public int TextOffsetX;
            public int TextOffsetY;
        }

        private sealed class LayerGroup
        {
            public string Name;
            public readonly List<AnnotLayer> Layers = new List<AnnotLayer>();
            public bool Visible = true;
            public bool Expanded = true;
            public bool Locked;
        }

        private sealed class LayerRowTarget
        {
            public LayerGroup Group;
            public AnnotLayer Layer;
            public bool IsGroup;
        }

        private sealed class LayerSnapshot
        {
            public string Name;
            public Bitmap Content;
            public Rectangle Bounds;
            public bool Visible;
            public bool Locked;
            public float Angle;
            public EditorTool Tool;
            public Color InkColor;
            public Color ForegroundColor;
            public string TextContent;
            public string TextFontFamily;
            public float TextFontSize;
            public bool TextBold;
            public bool TextItalic;
            public bool TextFill;
            public bool TextOutline;
            public int TextOffsetX;
            public int TextOffsetY;
        }

        private sealed class GroupSnapshot
        {
            public string Name;
            public bool Visible;
            public bool Expanded;
            public bool Locked;
            public List<LayerSnapshot> Layers;
        }

        private sealed class MenuColors : ProfessionalColorTable
        {
            public override Color MenuBorder { get { return Color.FromArgb(208, 211, 216); } }
            public override Color MenuItemBorder { get { return Color.FromArgb(210, 226, 246); } }
            public override Color MenuItemSelected { get { return Color.FromArgb(235, 243, 252); } }
            public override Color ToolStripDropDownBackground { get { return Color.White; } }
            public override Color ImageMarginGradientBegin { get { return Color.White; } }
            public override Color ImageMarginGradientMiddle { get { return Color.White; } }
            public override Color ImageMarginGradientEnd { get { return Color.White; } }
        }

        private readonly List<WinEntry> _windows = new List<WinEntry>();

        private readonly Font _badgeFont = new Font("Consolas", 9f, FontStyle.Bold);
        private readonly Font _tipFont = new Font("Microsoft YaHei", 9f);

        public bool Confirmed { get; private set; }
        public Rectangle SelectedScreenRect { get; private set; }
        public Bitmap SelectedBitmap { get; private set; }
        public CaptureMode Mode { get { return _mode; } }

        public CaptureOverlay(Bitmap screen, Rectangle screenBounds, CaptureMode mode)
            : this(screen, screenBounds, mode, Rectangle.Empty)
        {
        }

        public CaptureOverlay(Bitmap screen, Rectangle screenBounds, CaptureMode mode, Rectangle presetScreenRect)
        {
            _screen = screen;
            _screenBounds = screenBounds;
            _mode = mode;
            _presetSelection = presetScreenRect;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = screenBounds;
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            Cursor = Cursors.Cross;
            DoubleBuffered = true;

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint, true);

            _cursor = NativeMethods.CursorPosition();
            _cursor = new Point(_cursor.X - screenBounds.X, _cursor.Y - screenBounds.Y);

            CollectWindows();
        }

        private void CollectWindows()
        {
            uint ownPid = (uint)Process.GetCurrentProcess().Id;

            NativeMethods.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!NativeMethods.IsWindowVisible(h)) return true;

                uint pid;
                NativeMethods.GetWindowThreadProcessId(h, out pid);
                if (pid == ownPid) return true;

                NativeMethods.RECT r;
                if (!NativeMethods.GetWindowRect(h, out r)) return true;

                int w = r.Right - r.Left;
                int hgt = r.Bottom - r.Top;
                if (w < 8 || hgt < 8) return true;

                StringBuilder cls = new StringBuilder(64);
                NativeMethods.GetClassName(h, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" ||
                    c == "Windows.UI.Core.CoreWindow" || c == "ForegroundStaging")
                    return true;

                Rectangle rect = Rectangle.FromLTRB(
                    r.Left - _screenBounds.X, r.Top - _screenBounds.Y,
                    r.Right - _screenBounds.X, r.Bottom - _screenBounds.Y);
                rect.Intersect(new Rectangle(0, 0, _screenBounds.Width, _screenBounds.Height));
                if (rect.Width < 8 || rect.Height < 8) return true;

                StringBuilder title = new StringBuilder(256);
                NativeMethods.GetWindowText(h, title, title.Capacity);

                _windows.Add(new WinEntry
                {
                    Handle = h,
                    Rect = rect,
                    Title = title.ToString()
                });
                return true;
            }, IntPtr.Zero);
        }

        private void UpdateHover(Point client)
        {
            if (_mode != CaptureMode.Rect || _sel.Width > 1)
            {
                if (_hoverRect != Rectangle.Empty)
                {
                    _hoverRect = Rectangle.Empty;
                    _hoverWnd = IntPtr.Zero;
                    _hoverTitle = "";
                }
                return;
            }

            Point screen = new Point(client.X + _screenBounds.X, client.Y + _screenBounds.Y);
            WinEntry best = null;
            long bestArea = long.MaxValue;

            foreach (WinEntry e in _windows)
            {
                if (!e.Rect.Contains(screen)) continue;
                long area = (long)e.Rect.Width * e.Rect.Height;
                if (area < bestArea)
                {
                    bestArea = area;
                    best = e;
                }
            }

            if (best == null)
            {
                _hoverRect = Rectangle.Empty;
                _hoverTitle = "";
                _hoverWnd = IntPtr.Zero;
            }
            else
            {
                _hoverRect = best.Rect;
                _hoverTitle = best.Title;
                _hoverWnd = best.Handle;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Active = this;
            Activate();
            BringToFront();
            Cursor = Cursors.Cross;

            if (_mode == CaptureMode.Rect && _presetSelection.Width > 1 && _presetSelection.Height > 1)
            {
                Rectangle r = new Rectangle(
                    _presetSelection.X - _screenBounds.X,
                    _presetSelection.Y - _screenBounds.Y,
                    _presetSelection.Width, _presetSelection.Height);
                r.Intersect(new Rectangle(0, 0, ClientSize.Width, ClientSize.Height));
                if (r.Width > 8 && r.Height > 8)
                {
                    _sel = r;
                    EnterEditMode();
                }
            }
        }

        // ───────── 绘制 ─────────

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            if (_screen != null)
                g.DrawImageUnscaled(_screen, 0, 0);

            if (_editing && _work != null)
            {
                DrawEditScene(g);
                return;
            }

            if (_sel.Width > 1 && _sel.Height > 1)
            {
                DrawDimAround(g);

                using (Pen pen = new Pen(Accent, 2f))
                    g.DrawRectangle(pen, _sel);

                DrawHandles(g);
                DrawBadge(g);
            }
            else
            {
                using (SolidBrush dim = new SolidBrush(Color.FromArgb(115, 0, 0, 0)))
                    g.FillRectangle(dim, ClientRectangle);

                if (_hoverRect.Width > 1 && _hoverRect.Height > 1)
                    DrawWindowHint(g);

                DrawTip(g);
            }

            using (Pen cross = new Pen(Color.FromArgb(170, 255, 255, 255)))
            {
                cross.DashStyle = DashStyle.Dash;
                cross.DashPattern = new float[] { 4f, 4f };
                g.DrawLine(cross, _cursor.X, 0, _cursor.X, ClientSize.Height);
                g.DrawLine(cross, 0, _cursor.Y, ClientSize.Width, _cursor.Y);
            }

            // 拖动/移动/调整选区期间跳过放大镜绘制，让框选拖动更跟手。
            if (!_dragging && !_moving && !_resizing)
                DrawMagnifier(g);
        }

        private void DrawDimAround(Graphics g)
        {
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(105, 0, 0, 0)))
            {
                g.FillRectangle(dim, 0, 0, ClientSize.Width, _sel.Top);
                g.FillRectangle(dim, 0, _sel.Bottom, ClientSize.Width, ClientSize.Height - _sel.Bottom);
                g.FillRectangle(dim, 0, _sel.Top, _sel.Left, _sel.Height);
                g.FillRectangle(dim, _sel.Right, _sel.Top, ClientSize.Width - _sel.Right, _sel.Height);
            }
        }

        private Rectangle[] Handles()
        {
            int s = 8;
            int cx = _sel.Left + _sel.Width / 2;
            int cy = _sel.Top + _sel.Height / 2;

            return new Rectangle[]
            {
                new Rectangle(_sel.Left - s / 2, _sel.Top - s / 2, s, s),
                new Rectangle(cx - s / 2, _sel.Top - s / 2, s, s),
                new Rectangle(_sel.Right - s / 2, _sel.Top - s / 2, s, s),
                new Rectangle(_sel.Right - s / 2, cy - s / 2, s, s),
                new Rectangle(_sel.Right - s / 2, _sel.Bottom - s / 2, s, s),
                new Rectangle(cx - s / 2, _sel.Bottom - s / 2, s, s),
                new Rectangle(_sel.Left - s / 2, _sel.Bottom - s / 2, s, s),
                new Rectangle(_sel.Left - s / 2, cy - s / 2, s, s)
            };
        }

        private void DrawHandles(Graphics g)
        {
            Rectangle[] hs = Handles();
            using (SolidBrush b = new SolidBrush(Color.White))
            using (Pen p = new Pen(Accent, 1.4f))
            {
                foreach (Rectangle h in hs)
                {
                    g.FillRectangle(b, h);
                    g.DrawRectangle(p, h);
                }
            }
        }

        private void DrawBadge(Graphics g)
        {
            string text = string.Format("{0} × {1}", _sel.Width, _sel.Height);
            SizeF size = g.MeasureString(text, _badgeFont);
            int w = (int)size.Width + 12;
            int h = (int)size.Height + 6;

            int x = _sel.Left;
            int y = _sel.Top - h - 6;
            if (y < 2) y = _sel.Top + 6;
            if (x + w > ClientSize.Width) x = ClientSize.Width - w - 2;
            if (x < 2) x = 2;

            Rectangle box = new Rectangle(x, y, w, h);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(190, 20, 20, 20)))
                g.FillRectangle(bg, box);
            using (SolidBrush fg = new SolidBrush(Color.White))
                g.DrawString(text, _badgeFont, fg, x + 6, y + 3);
        }

        private void DrawTip(Graphics g)
        {
            string tip = _mode == CaptureMode.Scroll
                ? "拖动选择要滚动截取的区域 · Enter 开始 · 右键/Esc 取消"
                : "拖动选择区域 · 双击或 Enter 完成 · 右键/Esc 取消";

            SizeF size = g.MeasureString(tip, _tipFont);
            int w = (int)size.Width + 24;
            int h = (int)size.Height + 14;
            int x = (ClientSize.Width - w) / 2;
            int y = 28;

            Rectangle box = new Rectangle(x, y, w, h);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(200, 20, 20, 20)))
                g.FillRectangle(bg, box);
            using (Pen p = new Pen(Color.FromArgb(90, 255, 255, 255)))
                g.DrawRectangle(p, box);
            using (SolidBrush fg = new SolidBrush(Color.White))
                g.DrawString(tip, _tipFont, fg, x + 12, y + 7);
        }

        private void DrawWindowHint(Graphics g)
        {
            using (Pen p = new Pen(Accent, 2f))
                g.DrawRectangle(p, _hoverRect);

            string text = (_hoverTitle.Length > 0 ? _hoverTitle + "   " : "") +
                          _hoverRect.Width + " × " + _hoverRect.Height;
            SizeF sz = g.MeasureString(text, _tipFont);
            int w = (int)sz.Width + 16;
            int h = (int)sz.Height + 10;
            int x = _hoverRect.X + 6;
            int y = _hoverRect.Y - h - 8;
            if (y < 4) y = _hoverRect.Y + 6;
            if (x + w > ClientSize.Width) x = ClientSize.Width - w - 4;

            Rectangle box = new Rectangle(x, y, w, h);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(220, 20, 20, 20)))
                g.FillRectangle(bg, box);
            g.DrawString(text, _tipFont, Brushes.White, x + 8, y + 5);
        }

        private void DrawMagnifier(Graphics g)
        {
            if (_screen == null) return;
            Point screenPoint = new Point(_screenBounds.X + _cursor.X, _screenBounds.Y + _cursor.Y);
            ColorLoupe.Draw(g, _screen, _screenBounds.Location, screenPoint, _cursor, ClientSize,
                IsShiftDown(), Rectangle.Empty);
        }

        // ───────── 交互 ─────────

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _cursor = e.Location;

            if (_editing)
            {
                EditMouseDown(e);
                return;
            }

            if (e.Button == MouseButtons.Right)
            {
                if (_sel.Width > 1)
                {
                    _sel = Rectangle.Empty;
                    Invalidate();
                }
                else
                {
                    Close();
                }
                return;
            }

            if (e.Button != MouseButtons.Left) return;

            _pendingHover = (_sel.Width <= 1 && _mode == CaptureMode.Rect)
                ? _hoverRect
                : Rectangle.Empty;
            _pendingPoint = e.Location;

            if (_sel.Width > 1)
            {
                int hit = HitHandle(e.Location);
                if (hit >= 0)
                {
                    _resizing = true;
                    _handle = hit;
                    _dragRect = _sel;
                    _dragPoint = e.Location;
                    return;
                }
                if (_sel.Contains(e.Location))
                {
                    _moving = true;
                    _dragRect = _sel;
                    _dragPoint = e.Location;
                    return;
                }
            }

            _dragging = true;
            _anchor = e.Location;
            _sel = new Rectangle(e.Location, Size.Empty);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _cursor = e.Location;

            if (_editing)
            {
                EditMouseMove(e);
                return;
            }

            if (_dragging)
            {
                Point p = IsShiftDown() ? ConstrainSquarePoint(_anchor, e.Location) : e.Location;
                _sel = Normalize(_anchor, p);
            }
            else if (_moving)
            {
                int dx = e.X - _dragPoint.X;
                int dy = e.Y - _dragPoint.Y;
                _sel = new Rectangle(_dragRect.X + dx, _dragRect.Y + dy, _dragRect.Width, _dragRect.Height);
            }
            else if (_resizing)
            {
                _sel = ResizeRect(_dragRect, _handle, e.Location.X - _dragPoint.X, e.Location.Y - _dragPoint.Y);
            }
            else
            {
                UpdateCursor(e.Location);
                UpdateHover(e.Location);
            }

            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_editing && _layerPanel != null && _layerPanel.Visible)
            {
                _cursor = new Point(-1, -1);
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {            base.OnMouseUp(e);

            if (_editing)
            {
                EditMouseUp(e);
                MaybeEndAnnotationAction();
                return;
            }

            bool startedNewSelection = _dragging;

            if (_dragging)
            {
                _dragging = false;

                int dx = Math.Abs(e.X - _pendingPoint.X);
                int dy = Math.Abs(e.Y - _pendingPoint.Y);
                if (_pendingHover.Width > 1 && dx < 4 && dy < 4)
                {
                    _sel = _pendingHover;
                }
                else
                {
                    Point p = IsShiftDown() ? ConstrainSquarePoint(_anchor, e.Location) : e.Location;
                    _sel = Normalize(_anchor, p);
                    if (_sel.Width < 3 || _sel.Height < 3)
                        _sel = Rectangle.Empty;
                }
            }

            _pendingHover = Rectangle.Empty;

            _moving = false;
            _resizing = false;
            _handle = -1;
            Invalidate();

            if (_mode == CaptureMode.Rect && startedNewSelection &&
                !_editing && _sel.Width > 8 && _sel.Height > 8)
            {
                EnterEditMode();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_editing)
            {
                AdjustBrush(e.Delta > 0 ? 1 : -1);
                return;
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (_editing) return;
            if (e.Button == MouseButtons.Left && _sel.Contains(e.Location))
                Confirm();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_editing && !(_textInput != null && _textInput.Focused))
            {
                if (HandleEditShortcut(keyData)) return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private bool HandleEditShortcut(Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            if (keyData == Keys.Enter) { CopyWork(); return true; }

            AppSettings cfg = AppSettings.Current;
            if (HotkeyDef.Matches(cfg.EditorEyedropperHotkey, keyData))
            {
                ToggleEyedropperShortcut();
                return true;
            }
            if (HotkeyDef.Matches(cfg.EditorCopyFileHotkey, keyData)) { CopyFileWork(); return true; }
            if (HotkeyDef.Matches(cfg.EditorCopyHotkey, keyData)) { CopyWork(); return true; }
            if (HotkeyDef.Matches(cfg.EditorSaveHotkey, keyData)) { SaveWork(); return true; }
            if (HotkeyDef.Matches(cfg.EditorPinHotkey, keyData)) { PinWork(); return true; }
            if (HotkeyDef.Matches(cfg.EditorUndoHotkey, keyData)) { UndoWork(); return true; }
            if (HotkeyDef.Matches(cfg.EditorRedoHotkey, keyData)) { RedoWork(); return true; }
            return false;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.ShiftKey) Invalidate();
            if (_textInput != null && _textInput.Focused) return;
            if (e.KeyCode == Keys.C && !e.Control && !e.Alt && !e.Shift)
            {
                CopyHoverColor();
                e.Handled = true;
                return;
            }

            if (_editing)
            {
                if (_tool == EditorTool.Mouse && (_selectedLayer != null || _selectedGroup != null))
                {
                    if (e.KeyCode == Keys.Delete)
                    {
                        if (_selectedGroup != null) DeleteGroup(_selectedGroup);
                        else DeleteLayer(_selectedLayer);
                        e.Handled = true;
                        return;
                    }
                    if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right ||
                        e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
                    {
                        int dx = e.KeyCode == Keys.Left ? -1 : (e.KeyCode == Keys.Right ? 1 : 0);
                        int dy = e.KeyCode == Keys.Up ? -1 : (e.KeyCode == Keys.Down ? 1 : 0);
                        if (_selectedGroup != null) NudgeSelectedGroup(dx, dy);
                        else NudgeSelectedLayer(dx, dy);
                        e.Handled = true;
                        return;
                    }
                }
                if (HandleEditShortcut(e.KeyData)) e.Handled = true;
                return;
            }

            if (e.KeyCode == Keys.Escape)
            {
                Close();
            }
            else if (e.KeyCode == Keys.Enter)
            {
                if (_mode == CaptureMode.Rect) EnterEditMode();
                else Confirm();
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (e.KeyCode == Keys.ShiftKey) Invalidate();
        }

        private void UpdateCursor(Point p)
        {
            if (_sel.Width > 1)
            {
                int hit = HitHandle(p);
                if (hit >= 0)
                {
                    switch (hit)
                    {
                        case 0: case 4: Cursor = Cursors.SizeNWSE; return;
                        case 2: case 6: Cursor = Cursors.SizeNESW; return;
                        case 1: case 5: Cursor = Cursors.SizeNS; return;
                        case 3: case 7: Cursor = Cursors.SizeWE; return;
                    }
                }
                if (_sel.Contains(p))
                {
                    Cursor = Cursors.SizeAll;
                    return;
                }
            }
            Cursor = Cursors.Cross;
        }

        private int HitHandle(Point p)
        {
            Rectangle[] hs = Handles();
            for (int i = 0; i < hs.Length; i++)
            {
                Rectangle r = hs[i];
                r.Inflate(2, 2);
                if (r.Contains(p)) return i;
            }
            return -1;
        }

        private static Rectangle Normalize(Point a, Point b)
        {
            return new Rectangle(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
                Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        }

        private static Rectangle ResizeRect(Rectangle r, int handle, int dx, int dy)
        {
            int left = r.Left, top = r.Top, right = r.Right, bottom = r.Bottom;

            switch (handle)
            {
                case 0: left += dx; top += dy; break;
                case 1: top += dy; break;
                case 2: right += dx; top += dy; break;
                case 3: right += dx; break;
                case 4: right += dx; bottom += dy; break;
                case 5: bottom += dy; break;
                case 6: left += dx; bottom += dy; break;
                case 7: left += dx; break;
            }

            if (right - left < 2) right = left + 2;
            if (bottom - top < 2) bottom = top + 2;

            return new Rectangle(left, top, right - left, bottom - top);
        }

        // ───────── 内嵌标注 ─────────

        private void EnterEditMode()
        {
            if (_editing) return;

            Rectangle r = _sel;
            r.Intersect(new Rectangle(0, 0, _screen.Width, _screen.Height));
            if (r.Width < 8 || r.Height < 8) return;

            if (_work != null) _work.Dispose();
            if (_base != null) _base.Dispose();
            DisposeMarkerLayer();
            ResetMarkerLineState();
            ResetPenLineState();
            _work = _screen.Clone(r, PixelFormat.Format32bppArgb);
            _base = _screen.Clone(r, PixelFormat.Format32bppArgb);
            _sel = r;
            SelectedScreenRect = new Rectangle(r.X + _screenBounds.X, r.Y + _screenBounds.Y,
                r.Width, r.Height);

            _editing = true;
            _drawingEdit = false;
            _numberNext = 1;
            _tool = EditorTool.Mouse;
            _cursorActive = false;
            _cursor = new Point(-1, -1);
            ClearLayers();
            LayerGroup initialGroup = EnsureActiveGroup();
            _selectedGroup = initialGroup;
            _selectedLayer = null;
            foreach (Bitmap b in _editUndo) b.Dispose();
            _editUndo.Clear();
            _editUndoLayers.Clear();
            foreach (Bitmap b in _editRedo) b.Dispose();
            _editRedo.Clear();
            _editRedoLayers.Clear();
            if (_actionBefore != null)
            {
                _actionBefore.Dispose();
                _actionBefore = null;
            }

            BuildToolbar();
            BuildLayerPanel();
            UpdateToolButtons();
            ShowOptionsForTool();
            PositionToolbar();
            _toolbar.Visible = true;
            if (_layerPanel != null)
            {
                _layerPanel.Visible = true;
                if (_layerPanelButton != null) _layerPanelButton.Visible = false;
                RefreshLayerPanel();
                _layerPanel.BringToFront();
            }
            Cursor = Cursors.Default;
            InstallEditorHotkeyHook();
            Invalidate();
        }

        private void ExitEditMode()
        {
            RemoveTextInput(false);
            UninstallEditorHotkeyHook();
            _editing = false;
            _drawingEdit = false;
            _layerDragging = false;
            _layerResizing = false;
            _layerRotating = false;
            Capture = false;
            DisposeMarkerLayer();
            ResetMarkerLineState();
            ResetPenLineState();
            if (_actionBefore != null)
            {
                _actionBefore.Dispose();
                _actionBefore = null;
            }
            if (_toolbar != null) _toolbar.Visible = false;
            if (_optionsBar != null) _optionsBar.Visible = false;
            if (_layerPanel != null) _layerPanel.Visible = false;
            if (_layerPanelButton != null) _layerPanelButton.Visible = false;
            ClearLayers();
            if (_work != null)
            {
                _work.Dispose();
                _work = null;
            }
            if (_base != null)
            {
                _base.Dispose();
                _base = null;
            }
            foreach (Bitmap b in _editUndo) b.Dispose();
            _editUndo.Clear();
            _editUndoLayers.Clear();
            foreach (Bitmap b in _editRedo) b.Dispose();
            _editRedo.Clear();
            _editRedoLayers.Clear();
            _sel = Rectangle.Empty;
            Invalidate();
        }

        private void BuildToolbar()
        {
            if (_toolbar != null) return;

            EditorToolbar bar = new EditorToolbar();
            bar.CommandClicked += delegate(int index) { OnToolbarCommand(index); };
            bar.CommandRightClicked += delegate(int index) { OnToolbarRightClick(index); };
            bar.ColorMarkClicked += delegate { ShowOptionsMenu(); };
            bar.WheelStep += delegate(int step) { AdjustBrush(step); };

            _toolbar = bar;
            Controls.Add(bar);
            bar.BringToFront();

            EditorOptionsBar options = new EditorOptionsBar();
            options.ShapePicked += delegate(EditorTool tool)
            {
                EndMarkerInteraction();
                _shapeTool = tool;
                _tool = tool;
                UpdateToolButtons();
                ShowOptionsForTool();
                Invalidate();
            };
            options.ArrowPicked += delegate(EditorTool tool)
            {
                EndMarkerInteraction();
                _arrowTool = tool;
                _tool = tool;
                UpdateToolButtons();
                UpdateOptionsBarState();
                Invalidate();
            };
            options.ColorPicked += delegate(Color color)
            {
                _ink = color;
                _inkByTool[_tool] = color;
                _inkTool = _tool;
                UpdateToolButtons();
                UpdateOptionsBarState();
                ApplyTextOptionsToSelected();
                Invalidate();
            };
            options.WidthPicked += delegate(int width)
            {
                _width = width;
                UpdateOptionsBarState();
                UpdateToolButtons();
                Invalidate();
            };
            options.FillToggled += delegate(bool fill)
            {
                _shapeFill = fill;
                UpdateOptionsBarState();
                Invalidate();
            };
            options.StrokeStyleToggled += delegate(StrokeStyle style)
            {
                SetStroke(style);
                UpdateOptionsBarState();
                Invalidate();
            };
            options.BoldToggled += delegate(bool bold)
            {
                _textBold = bold;
                UpdateOptionsBarState();
                ApplyTextOptionsToSelected();
                Invalidate();
            };
            options.ItalicToggled += delegate(bool italic)
            {
                _textItalic = italic;
                UpdateOptionsBarState();
                ApplyTextOptionsToSelected();
                Invalidate();
            };
            options.TextFillToggled += delegate(bool fill)
            {
                _textFill = fill;
                UpdateOptionsBarState();
                ApplyTextOptionsToSelected();
                Invalidate();
            };
            options.TextOutlineToggled += delegate(bool outline)
            {
                _textOutline = outline;
                UpdateOptionsBarState();
                ApplyTextOptionsToSelected();
                Invalidate();
            };
            options.FontFamilyPicked += delegate(string family)
            {
                if (!string.IsNullOrEmpty(family)) _fontFamily = family;
                UpdateOptionsBarState();
                ApplyTextOptionsToSelected();
                Invalidate();
            };
            options.FontSizePicked += delegate(float size)
            {
                _fontSize = size;
                UpdateOptionsBarState();
                ApplyTextOptionsToSelected();
                Invalidate();
            };
            options.MarkerBrushToggled += delegate(bool brush)
            {
                EndMarkerInteraction();
                _markerBrushMode = brush;
                UpdateOptionsBarState();
                Invalidate();
            };
            options.PenLineToggled += delegate(bool line)
            {
                EndMarkerInteraction();
                _penLineMode = line;
                UpdateOptionsBarState();
                Invalidate();
            };
            options.EraserBoxToggled += delegate(bool box)
            {
                EndMarkerInteraction();
                _eraserBoxMode = box;
                UpdateOptionsBarState();
                Invalidate();
            };
            options.WheelStep += delegate(int step) { AdjustBrush(step); };

            _optionsBar = options;
            options.Visible = false;
            Controls.Add(options);
            options.BringToFront();
        }

        private static bool IsShapeTool(EditorTool tool)
        {
            return tool == EditorTool.Rect || tool == EditorTool.Ellipse ||
                   tool == EditorTool.RoundRect || tool == EditorTool.Line ||
                   tool == EditorTool.Number;
        }

        private void EnterMouseMode()
        {
            _tool = EditorTool.Mouse;
            _cursorActive = false;
            _cursor = new Point(-1, -1);
            if (_optionsBar != null) _optionsBar.Visible = false;
            Cursor = Cursors.Default;
            UpdateToolButtons();
            PositionToolbar();
            Invalidate();
        }

        private void EnterCursorMode()
        {
            _tool = EditorTool.Mouse;
            _cursorActive = true;
            _cursor = new Point(-1, -1);
            if (_optionsBar != null) _optionsBar.Visible = false;
            Cursor = Cursors.Default;
            UpdateToolButtons();
            PositionToolbar();
            Invalidate();
        }

        private void EnterEyedropper()
        {
            if (_tool == EditorTool.Eyedropper) return;
            _eyedropperReturnTool = _tool;
            _eyedropperTargetTool = ToolUsesInk(_tool)
                ? _tool
                : (ToolUsesInk(_inkTool) ? _inkTool : _shapeTool);
            _tool = EditorTool.Eyedropper;
            _cursor = new Point(-1, -1);
            Cursor = Cursors.Cross;
            ShowOptionsForTool();
            UpdateToolButtons();
            Invalidate();
        }

        private void ExitEyedropper()
        {
            EditorTool back = _eyedropperReturnTool;
            _tool = back == EditorTool.Eyedropper ? EditorTool.Mouse : back;
            _cursor = new Point(-1, -1);
            if (_tool == EditorTool.Mouse)
            {
                if (_optionsBar != null) _optionsBar.Visible = false;
                Cursor = Cursors.Default;
            }
            else
            {
                Cursor = Cursors.Cross;
                ShowOptionsForTool();
            }
            UpdateToolButtons();
            Invalidate();
        }

        private void ToggleEyedropperShortcut()
        {
            if (_tool == EditorTool.Eyedropper) ExitEyedropper();
            else EnterEyedropper();
        }

        private void InstallEditorHotkeyHook()
        {
            if (_editorKeyHook != IntPtr.Zero) return;
            _editorKeyHookProc = EditorKeyboardHook;
            _editorKeyHook = NativeMethods.SetWindowsHookEx(
                NativeMethods.WH_KEYBOARD_LL, _editorKeyHookProc,
                NativeMethods.GetModuleHandle(null), 0);
        }

        private void UninstallEditorHotkeyHook()
        {
            if (_editorKeyHook != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_editorKeyHook);
                _editorKeyHook = IntPtr.Zero;
            }
            _editorKeyHookProc = null;
            _editorKeyHookHeld = false;
        }

        /// <summary>
        /// 低级键盘钩子专门兜住单键吸管快捷键，避免搜狗等输入法把 V 当作输入前缀吃掉。
        /// 只在截图编辑窗口位于前台、且没有文字输入框获得焦点时拦截。
        /// </summary>
        private IntPtr EditorKeyboardHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0 && _editing)
                {
                    NativeMethods.KBDLLHOOKSTRUCT data =
                        (NativeMethods.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(
                            lParam, typeof(NativeMethods.KBDLLHOOKSTRUCT));
                    int msg = wParam.ToInt32();
                    HotkeyDef def = HotkeyDef.Parse(AppSettings.Current.EditorEyedropperHotkey);

                    bool down = msg == NativeMethods.WM_KEYDOWN || msg == NativeMethods.WM_SYSKEYDOWN;
                    bool up = msg == NativeMethods.WM_KEYUP || msg == NativeMethods.WM_SYSKEYUP;
                    if (def.Key != Keys.None && (int)def.Key == (int)data.vkCode && (down || up))
                    {
                        if (up)
                        {
                            if (_editorKeyHookHeld)
                            {
                                _editorKeyHookHeld = false;
                                return (IntPtr)1;
                            }
                            return NativeMethods.CallNextHookEx(_editorKeyHook, nCode, wParam, lParam);
                        }

                        if (!EditorHotkeyModifiersMatch(def) ||
                            NativeMethods.GetForegroundWindow() != Handle ||
                            IsTextEntryFocused())
                        {
                            return NativeMethods.CallNextHookEx(_editorKeyHook, nCode, wParam, lParam);
                        }

                        if (!_editorKeyHookHeld)
                        {
                            _editorKeyHookHeld = true;
                            try { ToggleEyedropperShortcut(); } catch { }
                        }
                        return (IntPtr)1;
                    }
                }
            }
            catch
            {
                // 钩子异常不能影响系统键盘输入
            }
            return NativeMethods.CallNextHookEx(_editorKeyHook, nCode, wParam, lParam);
        }

        private static bool EditorHotkeyModifiersMatch(HotkeyDef def)
        {
            uint mods = 0;
            if ((NativeMethods.GetKeyState(0x11) & 0x8000) != 0) mods |= NativeMethods.MOD_CONTROL;
            if ((NativeMethods.GetKeyState(0x12) & 0x8000) != 0) mods |= NativeMethods.MOD_ALT;
            if ((NativeMethods.GetKeyState(0x10) & 0x8000) != 0) mods |= NativeMethods.MOD_SHIFT;
            if ((NativeMethods.GetKeyState(0x5B) & 0x8000) != 0 ||
                (NativeMethods.GetKeyState(0x5C) & 0x8000) != 0) mods |= NativeMethods.MOD_WIN;
            return mods == def.Mods;
        }

        private bool IsTextEntryFocused()
        {
            IntPtr focus = NativeMethods.GetFocus();
            if (focus == IntPtr.Zero) return false;
            Control control = Control.FromHandle(focus);
            while (control != null)
            {
                if (control is TextBox) return true;
                control = control.Parent;
            }
            return false;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            UninstallEditorHotkeyHook();
            base.OnFormClosed(e);
        }

        internal void ToggleColorPicker()
        {
            if (_colorPicker != null && !_colorPicker.IsDisposed)
            {
                _colorPicker.Close();
                _colorPicker = null;
                return;
            }
            if (_screen == null) return;
            Bitmap screen = (Bitmap)_screen.Clone();
            _colorPicker = new ColorPickerForm(screen, _screenBounds);
            _colorPicker.FormClosed += delegate
            {
                _colorPicker = null;
                if (!IsDisposed) Activate();
            };
            _colorPicker.Show();
        }

        private void OnToolbarCommand(int index)
        {
            _cursor = new Point(-1, -1);
            if (_textInput != null) CommitText();
            EndMarkerInteraction();

            switch (index)
            {
                case EditorToolbar.IconCursor:
                    if (_cursorActive) { EnterMouseMode(); return; }
                    EnterCursorMode();
                    return;
                case EditorToolbar.IconShape:
                    if (IsShapeTool(_tool)) { EnterMouseMode(); return; }
                    _tool = _shapeTool;
                    Cursor = Cursors.Cross;
                    ShowOptionsForTool();
                    break;
                case EditorToolbar.IconArrow:
                    if (IsArrowTool(_tool)) { EnterMouseMode(); return; }
                    _tool = _arrowTool;
                    Cursor = Cursors.Cross;
                    ShowOptionsForTool();
                    break;
                case EditorToolbar.IconPen:
                    if (_tool == EditorTool.Pen) { EnterMouseMode(); return; }
                    _tool = EditorTool.Pen;
                    Cursor = Cursors.Cross;
                    ShowOptionsForTool();
                    break;
                case EditorToolbar.IconMarker:
                    if (_tool == EditorTool.Highlight) { EnterMouseMode(); return; }
                    _tool = EditorTool.Highlight;
                    Cursor = Cursors.Cross;
                    ShowOptionsForTool();
                    break;
                case EditorToolbar.IconMosaic:
                    if (_tool == EditorTool.Mosaic) { EnterMouseMode(); return; }
                    _tool = EditorTool.Mosaic;
                    Cursor = Cursors.Cross;
                    ShowOptionsForTool();
                    break;
                case EditorToolbar.IconText:
                    if (_tool == EditorTool.Text) { EnterMouseMode(); return; }
                    _tool = EditorTool.Text;
                    Cursor = Cursors.IBeam;
                    ShowOptionsForTool();
                    break;
                case EditorToolbar.IconEraser:
                    if (_tool == EditorTool.Eraser) { EnterMouseMode(); return; }
                    _tool = EditorTool.Eraser;
                    Cursor = Cursors.Cross;
                    ShowOptionsForTool();
                    break;
                case EditorToolbar.IconMount:
                    MountWork();
                    return;
                case EditorToolbar.IconUndo:
                    UndoWork();
                    return;
                case EditorToolbar.IconRedo:
                    RedoWork();
                    return;
                case EditorToolbar.IconClose:
                    Close();
                    return;
                case EditorToolbar.IconPin:
                    PinWork();
                    return;
                case EditorToolbar.IconSave:
                    SaveWork();
                    return;
                case EditorToolbar.IconCopy:
                    CopyWork();
                    return;
            }

            UpdateToolButtons();
        }

        private void OnToolbarMenu(int index)
        {
            if (index == EditorToolbar.IconShape)
            {
                ShowShapeMenu();
            }
            else if (index == EditorToolbar.IconArrow)
            {
                ShowArrowMenu();
            }
        }

        private void OnToolbarRightClick(int index)
        {
            // 二级菜单统一改为左键点击图标右下角的小三角；右键只保留复制为文件。
            if (index == EditorToolbar.IconCopy)
            {
                CopyFileWork();
            }
        }

        private void UpdateToolButtons()
        {
            if (_toolbar == null) return;
            SyncInkForTool();
            _toolbar.ActiveTool = _tool;
            _toolbar.CursorActive = _cursorActive;
            _toolbar.Ink = _ink;
            _toolbar.CanUndo = _editUndo.Count > 0;
            _toolbar.CanRedo = _editRedo.Count > 0;
            _toolbar.Invalidate();
            UpdateOptionsBarState();
        }

        private static EditorOptionsKind KindForTool(EditorTool tool)
        {
            switch (tool)
            {
                case EditorTool.Rect:
                case EditorTool.Ellipse:
                case EditorTool.RoundRect:
                case EditorTool.Line:
                case EditorTool.Number:
                    return EditorOptionsKind.Shape;
                case EditorTool.Arrow:
                case EditorTool.DoubleArrow:
                case EditorTool.ReverseArrow:
                case EditorTool.CurvedArrow:
                    return EditorOptionsKind.Arrow;
                case EditorTool.Pen: return EditorOptionsKind.Pen;
                case EditorTool.Highlight: return EditorOptionsKind.Marker;
                case EditorTool.Mosaic: return EditorOptionsKind.Mosaic;
                case EditorTool.Eraser: return EditorOptionsKind.Eraser;
                case EditorTool.Text: return EditorOptionsKind.Text;
                default: return EditorOptionsKind.None;
            }
        }

        private StrokeStyle StrokeForTool(EditorTool tool)
        {
            if (tool == EditorTool.Highlight) return _markerStroke;
            if (tool == EditorTool.Pen) return _penStroke;
            if (tool == EditorTool.Arrow || tool == EditorTool.DoubleArrow ||
                tool == EditorTool.ReverseArrow || tool == EditorTool.CurvedArrow)
                return _arrowStroke;
            return _shapeStroke;
        }

        private void SetStroke(StrokeStyle style)
        {
            if (_tool == EditorTool.Highlight) _markerStroke = style;
            else if (_tool == EditorTool.Pen) _penStroke = style;
            else if (_tool == EditorTool.Arrow || _tool == EditorTool.DoubleArrow ||
                     _tool == EditorTool.ReverseArrow || _tool == EditorTool.CurvedArrow)
                _arrowStroke = style;
            else _shapeStroke = style;
        }

        private static void ApplyStroke(Pen pen, StrokeStyle style)
        {
            pen.DashCap = DashCap.Round;
            if (style == StrokeStyle.Dash) pen.DashStyle = DashStyle.Dash;
            else if (style == StrokeStyle.Dot) pen.DashStyle = DashStyle.Dot;
        }

        /// <summary>切换工具时保存上一个工具的颜色，并恢复目标工具记住的颜色。</summary>
        private void SyncInkForTool()
        {
            if (_tool == EditorTool.Eyedropper) return;
            if (_inkTool == _tool) return;
            _inkByTool[_inkTool] = _ink;
            Color saved;
            if (_inkByTool.TryGetValue(_tool, out saved)) _ink = saved;
            _inkTool = _tool;
        }

        private void ShowOptionsForTool()
        {
            if (_optionsBar == null) return;
            EditorOptionsKind kind = KindForTool(_tool);
            if (kind == EditorOptionsKind.None)
            {
                _optionsBar.Visible = false;
                PositionToolbar();
                Invalidate();
                return;
            }

            UpdateOptionsBarState();
            _optionsBar.Kind = kind;
            _optionsBar.Visible = true;
            _optionsBar.BringToFront();
            PositionToolbar();
            Invalidate();
        }

        private void UpdateOptionsBarState()
        {
            if (_optionsBar == null) return;
            _optionsBar.ShapeTool = _shapeTool;
            _optionsBar.ArrowTool = _arrowTool;
            _optionsBar.Ink = _ink;
            _optionsBar.StrokeWidth = _width;
            _optionsBar.LineStyle = StrokeForTool(_tool);
            _optionsBar.ShapeFill = _shapeFill;
            _optionsBar.Bold = _textBold;
            _optionsBar.Italic = _textItalic;
            _optionsBar.TextFill = _textFill;
            _optionsBar.TextOutline = _textOutline;
            _optionsBar.MarkerBrushMode = _markerBrushMode;
            _optionsBar.PenLineMode = _penLineMode;
            _optionsBar.EraserBoxMode = _eraserBoxMode;
            _optionsBar.FontFamilyName = _fontFamily;
            _optionsBar.FontSize = _fontSize;
        }

        private void AdjustBrush(int step)
        {
            if (!_editing) return;
            if (_tool == EditorTool.Text)
            {
                _fontSize = Math.Max(8f, Math.Min(96f, _fontSize + step * 2f));
            }
            else
            {
                _width = Math.Max(1, Math.Min(30, _width + step));
            }
            UpdateToolButtons();
            UpdateOptionsBarState();
            Invalidate();
        }

        private void HideEditChrome()
        {
            HideEditChrome(true);
        }

        private void HideEditChrome(bool hideLayerPanel)
        {
            if (_toolbar != null) _toolbar.Visible = false;
            if (_optionsBar != null) _optionsBar.Visible = false;

            // 拖动选区边界期间图层面板（或收起小按钮）也一起隐藏，
            // 避免面板盖住四角手柄、吃掉鼠标事件或跟随移动产生拖影。
            if (hideLayerPanel && _layerPanel != null)
            {
                _chromePanelWasVisible = _layerPanel.Visible;
                if (_chromePanelWasVisible)
                {
                    _layerPanel.Visible = false;
                    Invalidate(_layerPanel.Bounds);
                }
            }
            if (hideLayerPanel && _layerPanelButton != null)
            {
                _chromePanelButtonWasVisible = _layerPanelButton.Visible;
                if (_chromePanelButtonWasVisible)
                {
                    _layerPanelButton.Visible = false;
                    Invalidate(_layerPanelButton.Bounds);
                }
            }
            Invalidate();
        }

        private void ShowEditChrome()
        {
            ShowEditChrome(true);
        }

        private void ShowEditChrome(bool restoreLayerPanel)
        {
            if (_toolbar != null) _toolbar.Visible = true;
            ShowOptionsForTool();

            if (restoreLayerPanel && _layerPanel != null)
            {
                if (_chromePanelWasVisible)
                {
                    _layerPanel.Visible = true;
                    _layerPanel.BringToFront();
                }
                _chromePanelWasVisible = false;
            }
            if (restoreLayerPanel && _layerPanelButton != null)
            {
                if (_chromePanelButtonWasVisible)
                {
                    _layerPanelButton.Visible = true;
                    _layerPanelButton.BringToFront();
                }
                _chromePanelButtonWasVisible = false;
            }
            PositionToolbar();
        }

        private void PositionToolbar()
        {
            if (_toolbar == null) return;
            int tw = _toolbar.Width;
            int th = _toolbar.Height;
            if (tw <= 0) tw = EditorToolbar.PreferredWidth;
            if (th <= 0) th = EditorToolbar.BarHeight;
            bool optionsVisible = _optionsBar != null && _optionsBar.Visible;
            int oh = optionsVisible ? _optionsBar.Height : 0;
            int totalH = th + oh;

            // 工具条右边缘与选区右边缘对齐，距选区底边 7px。
            int x = _sel.Right - tw;
            if (x + tw > ClientSize.Width - 8) x = ClientSize.Width - tw - 8;
            if (x < 8) x = 8;

            int y = _sel.Bottom + 7;
            if (y + totalH > ClientSize.Height - 8) y = _sel.Top - totalH - 7;
            if (y < 8) y = 8;

            // 二级选项条和主工具条拼成同一个圆角矩形，只在需要时向下展开。
            _toolbar.AttachedBottom = optionsVisible;
            if (_optionsBar != null) _optionsBar.AttachedTop = optionsVisible;

            _toolbar.Location = new Point(x, y);
            if (optionsVisible)
                _optionsBar.Location = new Point(x, y + th);
            PositionLayerPanel();
        }

        private void ShowOptionsMenu()
        {
            CloseOptionsMenu();
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.ShowImageMargin = false;
            menu.Font = new Font("Microsoft YaHei", 9f);
            menu.Renderer = new ToolStripProfessionalRenderer(new MenuColors());

            foreach (string hex in EditPalette)
            {
                Color c = ColorTranslator.FromHtml("#" + hex);
                ToolStripMenuItem item = new ToolStripMenuItem(hex, MakeSwatch(c));
                item.Tag = c;
                item.Click += delegate(object s, EventArgs a)
                {
                    _ink = (Color)((ToolStripMenuItem)s).Tag;
                    _inkByTool[_tool] = _ink;
                    _inkTool = _tool;
                    UpdateToolButtons();
                };
                menu.Items.Add(item);
            }

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem widthRoot = new ToolStripMenuItem("线宽 " + _width);
            foreach (int w in new int[] { 2, 3, 4, 6, 8 })
            {
                ToolStripMenuItem wi = new ToolStripMenuItem(w + " px");
                wi.Checked = w == _width;
                wi.Tag = w;
                wi.Click += delegate(object s, EventArgs a)
                {
                    _width = (int)((ToolStripMenuItem)s).Tag;
                };
                widthRoot.DropDownItems.Add(wi);
            }
            menu.Items.Add(widthRoot);

            ToolStripMenuItem strokeRoot = new ToolStripMenuItem("线型");
            StrokeStyle currentStroke = StrokeForTool(_tool);
            foreach (StrokeStyle style in new[] { StrokeStyle.Solid, StrokeStyle.Dash, StrokeStyle.Dot })
            {
                ToolStripMenuItem si = new ToolStripMenuItem(
                    style == StrokeStyle.Solid ? "实线" : style == StrokeStyle.Dash ? "虚线" : "点线");
                si.Checked = currentStroke == style;
                si.Tag = style;
                si.Click += delegate(object s, EventArgs a)
                {
                    SetStroke((StrokeStyle)((ToolStripMenuItem)s).Tag);
                    UpdateOptionsBarState();
                    Invalidate();
                };
                strokeRoot.DropDownItems.Add(si);
            }
            menu.Items.Add(strokeRoot);

            ToolStripMenuItem fillItem = new ToolStripMenuItem("文字底色");
            fillItem.CheckOnClick = true;
            fillItem.Checked = _textFill;
            fillItem.CheckedChanged += delegate { _textFill = fillItem.Checked; };
            menu.Items.Add(fillItem);

            _optionsMenu = menu;
            Point screen = _toolbar.PointToScreen(new Point(
                _toolbar.Width - 8, EditorToolbar.BarHeight));
            menu.Show(screen);
        }

        private void CloseOptionsMenu()
        {
            if (_optionsMenu != null)
            {
                _optionsMenu.Dispose();
                _optionsMenu = null;
            }
        }

        private void ShowShapeMenu()
        {
            ShowToolChoice("形状", new EditorTool[]
            {
                EditorTool.Rect, EditorTool.Ellipse, EditorTool.RoundRect,
                EditorTool.Line, EditorTool.Number
            }, delegate(EditorTool tool)
            {
                _shapeTool = tool;
                _tool = tool;
            }, EditorToolbar.IconShape);
        }

        private void ShowArrowMenu()
        {
            ShowToolChoice("箭头", new EditorTool[]
            {
                EditorTool.Arrow, EditorTool.DoubleArrow,
                EditorTool.ReverseArrow, EditorTool.CurvedArrow
            }, delegate(EditorTool tool)
            {
                _arrowTool = tool;
                _tool = tool;
            }, EditorToolbar.IconArrow);
        }

        private void ShowTextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.ShowImageMargin = false;
            menu.Font = new Font("Microsoft YaHei", 9f);

            ToolStripMenuItem fill = new ToolStripMenuItem("文字底色");
            fill.CheckOnClick = true;
            fill.Checked = _textFill;
            fill.CheckedChanged += delegate { _textFill = fill.Checked; };
            menu.Items.Add(fill);

            ShowToolbarMenu(menu, EditorToolbar.IconText);
        }

        private void ShowSaveMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.ShowImageMargin = false;
            menu.Font = new Font("Microsoft YaHei", 9f);
            ToolStripMenuItem item = new ToolStripMenuItem("保存到文件…");
            item.Click += delegate { SaveWork(); };
            menu.Items.Add(item);
            Point screen = _toolbar.PointToScreen(new Point(
                _toolbar.Right - 30, EditorToolbar.BarHeight));
            menu.Show(screen);
        }

        private void ShowToolChoice(string title, EditorTool[] tools, Action<EditorTool> apply, int iconIndex)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.ShowImageMargin = false;
            menu.Font = new Font("Microsoft YaHei", 9f);
            ToolStripMenuItem header = new ToolStripMenuItem(title);
            header.Enabled = false;
            menu.Items.Add(header);

            foreach (EditorTool tool in tools)
            {
                ToolStripMenuItem item = new ToolStripMenuItem(ToolName(tool));
                item.Checked = _tool == tool || (_tool == _shapeTool && tool == _shapeTool);
                item.Tag = tool;
                item.Click += delegate(object s, EventArgs a)
                {
                    EditorTool picked = (EditorTool)((ToolStripMenuItem)s).Tag;
                    apply(picked);
                    UpdateToolButtons();
                };
                menu.Items.Add(item);
            }

            ShowToolbarMenu(menu, iconIndex);
        }

        /// <summary>把二级菜单贴在该图标下方；下方空间不够时翻到工具条上方，避免落进任务栏。</summary>
        private void ShowToolbarMenu(ContextMenuStrip menu, int iconIndex)
        {
            Point anchor = _toolbar.MenuAnchorScreen(iconIndex);
            Size size = menu.GetPreferredSize(Size.Empty);
            Rectangle work = Screen.FromPoint(anchor).WorkingArea;
            int top = _toolbar.PointToScreen(Point.Empty).Y;
            if (anchor.Y + size.Height > work.Bottom - 4)
            {
                anchor.Y = top - size.Height - 2;
            }
            if (anchor.X + size.Width > work.Right - 4)
            {
                anchor.X = work.Right - size.Width - 4;
            }
            if (anchor.X < work.Left) anchor.X = work.Left;
            menu.Show(anchor);
        }

        private static string ToolName(EditorTool tool)
        {
            switch (tool)
            {
                case EditorTool.Rect: return "矩形";
                case EditorTool.Ellipse: return "椭圆";
                case EditorTool.RoundRect: return "圆角矩形";
                case EditorTool.Line: return "直线";
                case EditorTool.Number: return "序号";
                case EditorTool.Arrow: return "单向箭头";
                case EditorTool.DoubleArrow: return "双向箭头";
                case EditorTool.ReverseArrow: return "反向箭头";
                case EditorTool.CurvedArrow: return "曲线箭头";
                case EditorTool.Mouse: return "鼠标";
            }
            return tool.ToString();
        }

        private void DrawEditScene(Graphics g)
        {
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(115, 0, 0, 0)))
                g.FillRectangle(dim, ClientRectangle);

            if (_editResizing)
            {
                // Snipaste 式：拖动边界期间画面保持 1:1，不做拉伸缩放。
                // 先画新选区对应的屏幕原始内容，再把旧画面（含标注）平铺到
                // 原相对位置；超出新选区的部分被裁剪。松手后才重采样贴合。
                Rectangle clip = _sel;
                System.Drawing.Drawing2D.GraphicsState state = g.Save();
                g.SetClip(clip, System.Drawing.Drawing2D.CombineMode.Replace);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.DrawImage(_screen, clip, clip.X, clip.Y, clip.Width, clip.Height,
                    GraphicsUnit.Pixel);
                int offX = _editResizeSourceSel.X - _sel.X;
                int offY = _editResizeSourceSel.Y - _sel.Y;
                g.DrawImageUnscaled(_work, _sel.X + offX, _sel.Y + offY);
                g.Restore(state);
            }
            else if (_selDragging)
            {
                // 移动选框：只移动选框本身。框内直接显示冻结屏幕在新位置的原画面，
                // 图层标注钉在屏幕上原地不动（画面与内容都不跟随选框）。
                Rectangle clip = _sel;
                System.Drawing.Drawing2D.GraphicsState state = g.Save();
                g.SetClip(clip, System.Drawing.Drawing2D.CombineMode.Replace);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.DrawImage(_screen, clip, clip.X, clip.Y, clip.Width, clip.Height,
                    GraphicsUnit.Pixel);
                g.Restore(state);
                DrawLayersPinned(g);
            }
            else
            {
                g.DrawImageUnscaled(_work, _sel.Location);
                if (_markerLayer != null)
                    DrawMarkerLayerAt(g, new Rectangle(_sel.X, _sel.Y, _work.Width, _work.Height), 80f / 255f);
            }

            using (Pen border = new Pen(Accent, 1f))
                g.DrawRectangle(border, _sel.X, _sel.Y, _sel.Width - 1, _sel.Height - 1);

            DrawSelectionHandles(g);
            DrawSelectionSize(g);

            if (_drawingEdit && (_tool == EditorTool.Rect || _tool == EditorTool.Ellipse ||
                                 _tool == EditorTool.RoundRect || _tool == EditorTool.Arrow ||
                                 _tool == EditorTool.DoubleArrow || _tool == EditorTool.ReverseArrow ||
                                 _tool == EditorTool.CurvedArrow || _tool == EditorTool.Line ||
                                 (_tool == EditorTool.Eraser && _eraserBoxMode)))
            {
                DrawEditPreview(g);
            }

            if (!_editResizing)
            {
                DrawMarkerLinePreview(g);
                DrawPenLinePreview(g);
                DrawArrowPreview(g);
                DrawShiftLinePreview(g);
            }

            if (_textInput != null)
                DrawTextEditor(g);

            if (!_editResizing && !_selDragging)
            {
                // 拖动边界 / 移动选框期间图层坐标尚未同步，跳过选中框/手柄绘制，避免错位视觉。
                DrawSelectedGroup(g);
                DrawSelectedLayer(g);
            }
            DrawHoverInfo(g);
        }

        private void DrawLayersPinned(Graphics g)
        {
            // 移动选框期间：所有图层按「拖动开始时」的屏幕位置绘制，钉在屏幕上不动。
            if (_selDragStartRect.Width == 0) return;
            Rectangle start = _selDragStartRect;
            for (int i = 0; i < _layers.Count; i++)
            {
                AnnotLayer layer = _layers[i];
                if (!IsLayerVisible(layer) || layer.Content == null) continue;
                Rectangle bounds = layer.Bounds;
                Rectangle screen = new Rectangle(
                    start.X + bounds.X, start.Y + bounds.Y, bounds.Width, bounds.Height);
                System.Drawing.Drawing2D.GraphicsState state = g.Save();
                if (Math.Abs(layer.Angle) > 0.01f)
                {
                    PointF center = new PointF(screen.X + screen.Width / 2f,
                        screen.Y + screen.Height / 2f);
                    g.TranslateTransform(center.X, center.Y);
                    g.RotateTransform(layer.Angle);
                    g.TranslateTransform(-center.X, -center.Y);
                }
                if (layer.Tool == EditorTool.Eraser && _base != null)
                {
                    Rectangle src = Rectangle.Intersect(
                        new Rectangle(0, 0, _base.Width, _base.Height), bounds);
                    if (src.Width > 0 && src.Height > 0)
                    {
                        Rectangle dst = new Rectangle(
                            screen.X + (src.X - bounds.X), screen.Y + (src.Y - bounds.Y),
                            src.Width, src.Height);
                        g.DrawImage(_base, dst, src, GraphicsUnit.Pixel);
                    }
                }
                else
                {
                    g.DrawImage(layer.Content, screen);
                }
                g.Restore(state);
            }
        }

        private Rectangle LoupeAvoidRect()
        {            Rectangle r = Rectangle.Empty;
            if (_toolbar != null && _toolbar.Visible) r = _toolbar.Bounds;
            if (_optionsBar != null && _optionsBar.Visible)
                r = r.Width > 0 ? Rectangle.Union(r, _optionsBar.Bounds) : _optionsBar.Bounds;
            if (_layerPanel != null && _layerPanel.Visible)
                r = r.Width > 0 ? Rectangle.Union(r, _layerPanel.Bounds) : _layerPanel.Bounds;
            return r;
        }

        private void CopyHoverColor()        {
            Color c = Color.Black;
            if (_editing && _work != null)
            {
                int x = _cursor.X - _sel.Left;
                int y = _cursor.Y - _sel.Top;
                if (x < 0 || y < 0 || x >= _work.Width || y >= _work.Height) return;
                c = _work.GetPixel(x, y);
            }
            else if (_screen != null)
            {
                if (_cursor.X < 0 || _cursor.Y < 0 ||
                    _cursor.X >= _screen.Width || _cursor.Y >= _screen.Height) return;
                c = _screen.GetPixel(_cursor.X, _cursor.Y);
            }
            else
            {
                return;
            }

            try { Clipboard.SetText(ColorLoupe.Format(c, IsShiftDown())); } catch { }
        }

        private void PickEyedropperColor(Point p)
        {
            Color c;
            if (_editing && _work != null && _sel.Contains(p))
            {
                int x = p.X - _sel.Left;
                int y = p.Y - _sel.Top;
                if (x < 0 || y < 0 || x >= _work.Width || y >= _work.Height) return;
                c = _work.GetPixel(x, y);
            }
            else if (_screen != null && p.X >= 0 && p.Y >= 0 &&
                     p.X < _screen.Width && p.Y < _screen.Height)
            {
                c = _screen.GetPixel(p.X, p.Y);
            }
            else
            {
                return;
            }

            // 有选中的标注控件时，直接把该控件改成吸到的颜色；否则只更新当前工具颜色。
            RecolorSelectedLayer(c);
            _ink = c;
            _inkByTool[_eyedropperTargetTool] = c;
            _inkTool = _eyedropperTargetTool;

            ExitEyedropper();
        }

        /// <summary>把选中标注层里原本属于该控件主色的像素替换成新颜色，保留文字/序号的反差前景。</summary>
        private bool RecolorSelectedLayer(Color c)
        {
            AnnotLayer layer = _selectedLayer;
            if (layer == null || layer.Content == null ||
                IsLayerLocked(layer) || layer.InkColor.IsEmpty)
                return false;

            PushLayerUndo();
            Bitmap next = (Bitmap)layer.Content.Clone();
            Color foreground = Color.Empty;
            if (!layer.ForegroundColor.IsEmpty)
                foreground = Luminance(c) > 0.55 ? Color.Black : Color.White;

            int tolerance = (layer.Tool == EditorTool.Text || layer.Tool == EditorTool.Number) ? 110 : 200;
            int toleranceSq = tolerance * tolerance;
            Rectangle area = new Rectangle(0, 0, next.Width, next.Height);
            BitmapData data = null;
            try
            {
                data = next.LockBits(area, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                int stride = data.Stride;
                byte[] bytes = new byte[stride * next.Height];
                Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);

                for (int y = 0; y < next.Height; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < next.Width; x++)
                    {
                        int i = row + x * 4;
                        if (bytes[i + 3] == 0) continue;

                        Color pixel = Color.FromArgb(bytes[i + 3], bytes[i + 2], bytes[i + 1], bytes[i]);
                        if (ColorDistanceSq(pixel, layer.InkColor) <= toleranceSq)
                        {
                            bytes[i] = (byte)c.B;
                            bytes[i + 1] = (byte)c.G;
                            bytes[i + 2] = (byte)c.R;
                        }
                        else if (!foreground.IsEmpty && !layer.ForegroundColor.IsEmpty &&
                                 ColorDistanceSq(pixel, layer.ForegroundColor) <= toleranceSq)
                        {
                            bytes[i] = (byte)foreground.B;
                            bytes[i + 1] = (byte)foreground.G;
                            bytes[i + 2] = (byte)foreground.R;
                        }
                    }
                }
                Marshal.Copy(bytes, 0, data.Scan0, bytes.Length);
            }
            finally
            {
                if (data != null) next.UnlockBits(data);
            }

            layer.Content = next;
            layer.InkColor = c;
            if (!foreground.IsEmpty) layer.ForegroundColor = foreground;
            RebuildWorkFromLayers();
            RefreshLayerPanel();
            Invalidate();
            return true;
        }

        private static double Luminance(Color c)
        {
            return (c.R * 0.299 + c.G * 0.587 + c.B * 0.114) / 255.0;
        }

        private static int ColorDistanceSq(Color a, Color b)
        {
            int dr = a.R - b.R;
            int dg = a.G - b.G;
            int db = a.B - b.B;
            return dr * dr + dg * dg + db * db;
        }

        private void DrawHoverInfo(Graphics g)
        {
            if (_tool == EditorTool.Eyedropper && _screen != null &&
                _cursor.X >= 0 && _cursor.Y >= 0)
            {
                Bitmap source = _editing && _work != null && _sel.Contains(_cursor)
                    ? _work : _screen;
                Point origin = source == _work
                    ? new Point(_screenBounds.X + _sel.Left, _screenBounds.Y + _sel.Top)
                    : _screenBounds.Location;
                Point eyeScreenPoint = new Point(_screenBounds.X + _cursor.X, _screenBounds.Y + _cursor.Y);
                ColorLoupe.Draw(g, source, origin, eyeScreenPoint, _cursor, ClientSize,
                    IsShiftDown(), LoupeAvoidRect());
                return;
            }

            if (!_editing || _work == null || _textInput != null) return;
            if (_editResizing) return;
            if (_cursor.X < _sel.Left || _cursor.Y < _sel.Top ||
                _cursor.X >= _sel.Right || _cursor.Y >= _sel.Bottom) return;
            if (_drawingEdit || _arrowGesture || _markerLineActive || _penLineActive ||
                _layerDragging || _layerResizing || _layerRotating) return;

            Point screenPoint = new Point(_screenBounds.X + _cursor.X, _screenBounds.Y + _cursor.Y);
            Point sourceOrigin = new Point(_screenBounds.X + _sel.Left, _screenBounds.Y + _sel.Top);
            ColorLoupe.Draw(g, _work, sourceOrigin, screenPoint, _cursor, ClientSize,
                IsShiftDown(), LoupeAvoidRect());
        }

        private Font CreateTextFont()
        {
            return CreateFont(_fontFamily, _fontSize, _textBold, _textItalic);
        }

        private static Font CreateFont(string family, float size, bool bold, bool italic)
        {
            FontStyle style = FontStyle.Regular;
            if (bold) style |= FontStyle.Bold;
            if (italic) style |= FontStyle.Italic;
            try
            {
                return new Font(family, Math.Max(8f, size), style, GraphicsUnit.Point);
            }
            catch
            {
                return new Font("Microsoft YaHei", Math.Max(8f, size), style, GraphicsUnit.Point);
            }
        }

        private void DrawTextEditor(Graphics g)
        {
            if (_work == null || _textInput == null) return;

            string text = _textInput.Text ?? "";
            using (Font font = CreateTextFont())
            {
                Point origin = new Point(_sel.Left + _textPos.X, _sel.Top + _textPos.Y);
                SizeF measured = g.MeasureString(text, font);

                if (_textFill && text.Length > 0)
                {
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(225, _ink)))
                        g.FillRectangle(bg, origin.X - 4, origin.Y - 2,
                            measured.Width + 8, measured.Height + 4);
                }

                using (SolidBrush brush = new SolidBrush(
                    _textFill
                        ? (((_ink.R * 0.299 + _ink.G * 0.587 + _ink.B * 0.114) / 255.0) > 0.55
                            ? Color.Black : Color.White)
                        : _ink))
                {
                    if (_textOutline && !_textFill)
                        DrawOutlinedText(g, text, font, brush, origin.X, origin.Y);
                    else
                        g.DrawString(text, font, brush, origin.X, origin.Y);
                }

                if (_caretOn)
                {
                    int caret = Math.Max(0, Math.Min(_textInput.SelectionStart, text.Length));
                    float caretX = origin.X;
                    if (caret > 0)
                        caretX += g.MeasureString(text.Substring(0, caret), font).Width;
                    float caretHeight = font.GetHeight(g);
                    using (Pen caretPen = new Pen(_ink, 1f))
                        g.DrawLine(caretPen, caretX, origin.Y, caretX, origin.Y + caretHeight);
                }
            }
        }

        private void DrawOutlinedText(Graphics g, string text, Font font, Brush fill, float x, float y)
        {
            DrawOutlinedText(g, text, font, fill, x, y, _ink, _fontSize);
        }

        private static void DrawOutlinedText(Graphics g, string text, Font font, Brush fill,
            float x, float y, Color ink, float fontSize)
        {
            double lum = (ink.R * 0.299 + ink.G * 0.587 + ink.B * 0.114) / 255.0;
            Color outline = lum > 0.55 ? Color.Black : Color.White;
            float o = Math.Min(2.2f, Math.Max(1.2f, fontSize / 22f));
            using (SolidBrush edge = new SolidBrush(outline))
            {
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    g.DrawString(text, font, edge, x + dx * o, y + dy * o);
                }
            }
            g.DrawString(text, font, fill, x, y);
        }

        private void DrawSelectionHandles(Graphics g)
        {
            int[] xs = { _sel.Left, _sel.Left + _sel.Width / 2, _sel.Right - 1 };
            int[] ys = { _sel.Top, _sel.Top + _sel.Height / 2, _sel.Bottom - 1 };
            const int r = 3;

            using (SolidBrush fill = new SolidBrush(Color.White))
            using (Pen edge = new Pen(Accent, 1f))
            {
                for (int yi = 0; yi < 3; yi++)
                {
                    for (int xi = 0; xi < 3; xi++)
                    {
                        if (xi == 1 && yi == 1) continue;
                        g.FillEllipse(fill, xs[xi] - r, ys[yi] - r, r * 2 + 1, r * 2 + 1);
                        g.DrawEllipse(edge, xs[xi] - r, ys[yi] - r, r * 2 + 1, r * 2 + 1);
                    }
                }
            }
        }

        private void DrawSelectionSize(Graphics g)
        {
            string text = _sel.Width + " × " + _sel.Height + " px";
            Size size = TextRenderer.MeasureText(text, _badgeFont);
            int w = size.Width + 14;
            int h = size.Height + 6;
            int x = _sel.Left + (_sel.Width - w) / 2;
            int y = _sel.Top - h - 7;
            if (y < 4) y = _sel.Top + 7;
            if (x < 4) x = 4;
            if (x + w > ClientSize.Width - 4) x = ClientSize.Width - w - 4;

            Rectangle box = new Rectangle(x, y, w, h);
            using (GraphicsPath path = RoundRectPath(box, 4f))
            {
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(225, 40, 42, 46)))
                    g.FillPath(bg, path);
                TextRenderer.DrawText(g, text, _badgeFont, box, Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        private void DrawEditPreview(Graphics g)
        {
            PointF a = new PointF(_sel.Left + _p1.X, _sel.Top + _p1.Y);
            Point cp = ConstrainShapePoint(_p1, _p2);
            PointF b = new PointF(_sel.Left + cp.X, _sel.Top + cp.Y);
            RectangleF rect = new RectangleF(
                Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
                Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

            if (_tool == EditorTool.Eraser)
            {
                if (rect.Width < 1f || rect.Height < 1f) return;
                using (SolidBrush veil = new SolidBrush(Color.FromArgb(38, 229, 57, 53)))
                    g.FillRectangle(veil, rect);
                using (Pen dash = new Pen(Color.FromArgb(229, 57, 53), 1.6f))
                {
                    dash.DashStyle = DashStyle.Dash;
                    dash.DashCap = DashCap.Round;
                    g.DrawRectangle(dash, rect.X, rect.Y, rect.Width, rect.Height);
                }
                return;
            }

            if ((_tool == EditorTool.Rect || _tool == EditorTool.Ellipse ||
                 _tool == EditorTool.RoundRect) && (rect.Width < 1f || rect.Height < 1f))
                return;

            using (Pen p = new Pen(_ink, _width))
            {
                ApplyStroke(p, StrokeForTool(_tool));
                using (SolidBrush fill = new SolidBrush(_ink))
                {
                    if (_tool == EditorTool.Rect)
                    {
                        if (_shapeFill) g.FillRectangle(fill, rect);
                        g.DrawRectangle(p, rect.X, rect.Y, rect.Width, rect.Height);
                    }
                    else if (_tool == EditorTool.Ellipse)
                    {
                        if (_shapeFill) g.FillEllipse(fill, rect);
                        g.DrawEllipse(p, rect);
                    }
                    else if (_tool == EditorTool.RoundRect)
                    {
                        using (GraphicsPath path = RoundRectPath(rect, Math.Max(6f, _width * 3f)))
                        {
                            if (_shapeFill) g.FillPath(fill, path);
                            g.DrawPath(p, path);
                        }
                    }
                    else if (_tool == EditorTool.Arrow) DrawInlineArrow(g, p, a, b, false);
                    else if (_tool == EditorTool.DoubleArrow) DrawInlineArrow(g, p, a, b, true);
                    else if (_tool == EditorTool.ReverseArrow) DrawInlineArrow(g, p, b, a, false);
                    else if (_tool == EditorTool.CurvedArrow) DrawInlineCurvedArrow(g, p, a, b);
                    else if (_tool == EditorTool.Line) g.DrawLine(p, a, b);
                }
            }
        }

        private void EditMouseDown(MouseEventArgs e)
        {
            _cursor = e.Location;

            if (e.Button == MouseButtons.Right)
            {
                if (_curveAdjusting)
                {
                    CommitCurvePreview();
                    return;
                }
                if (_arrowPending)
                {
                    EndArrowInteraction();
                    return;
                }
                if (TryEndActiveLine())
                    return;
                if (!HasWorkChanges())
                {
                    ExitEditMode();
                }
                // 已有标注时右键不做破坏性退出；按 Esc 或工具条关闭按钮退出。
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            if (_work == null) return;

            if (_textInput != null)
            {
                CommitText();
                if (_sel.Contains(e.Location) && _tool != EditorTool.Mouse) return;
            }

            if (_tool == EditorTool.Eyedropper)
            {
                PickEyedropperColor(e.Location);
                return;
            }

            if (_curveAdjusting)
            {
                CommitCurvePreview();
                return;
            }

            if (_tool == EditorTool.Mouse && _cursorActive && _selectedLayer != null)
            {
                int layerHandle = HitLayerHandle(e.Location);
                if (layerHandle == 8)
                {
                    BeginLayerRotate(e.Location);
                    return;
                }
                if (layerHandle >= 0)
                {
                    BeginLayerResize(layerHandle, e.Location);
                    return;
                }
            }

            int hit = HitHandle(e.Location);
            if (hit < 0) hit = HitEdge(e.Location);
            if (hit >= 0)
            {
                EndArrowInteraction();
                EndMarkerInteraction();
                BeginEditResize(hit, e.Location);
                return;
            }

            if (!_sel.Contains(e.Location))
            {
                EndArrowInteraction();
                EndMarkerInteraction();
                ResizeSelectionByClick(e.Location);
                return;
            }

            Point rel = ClampWork(new Point(e.Location.X - _sel.Left, e.Location.Y - _sel.Top));

            if (_tool == EditorTool.Mouse)
            {
                MouseModeDown(e);
                return;
            }

            if (IsArrowTool(_tool))
            {
                BeginArrowGesture(rel);
                return;
            }

            if (_tool == EditorTool.Text)
            {
                ShowTextInput(e.Location);
                return;
            }

            if (_tool == EditorTool.Number)
            {
                PushWorkUndo();
                DrawNumber(rel);
                _numberNext++;
                Invalidate();
                return;
            }

            if (IsShiftDown() && CanShiftStraightLine(_tool) &&
                !(_tool == EditorTool.Eraser && _eraserBoxMode))
            {
                BeginShiftLine(rel);
                return;
            }

            if (_tool == EditorTool.Highlight)
            {
                if (!_markerBrushMode)
                {
                    // 默认直线/折线模式：第一次单击落锚点，之后每次点击或拖动都从锚点连线。
                    if (!_markerLineActive)
                    {
                        _markerLineActive = true;
                        _markerLineStarted = false;
                        _markerLineAnchor = rel;
                    }
                    _markerLineCurrent = rel;
                    _p1 = _markerLineAnchor;
                    _p2 = rel;
                    _last = rel;
                    _markerLineDragStarted = false;
                    _markerLineShiftStarted = false;
                    _markerLineDragLast = _markerLineAnchor;
                    _drawingEdit = true;
                    Invalidate();
                    return;
                }

                PushWorkUndo();
                _drawingEdit = true;
                _p1 = rel;
                _p2 = rel;
                _last = rel;
                EnsureMarkerLayer();
                DrawMarkerLayerLine(rel, rel);
                Invalidate();
                return;
            }

            if (_tool == EditorTool.Pen && _penLineMode)
            {
                // 折线模式：第一次单击落锚点，之后每次单击/拖动都从锚点连线。
                if (!_penLineActive)
                {
                    _penLineActive = true;
                    _penLineStarted = false;
                    _penLineAnchor = rel;
                }
                _penLineCurrent = rel;
                _p1 = _penLineAnchor;
                _p2 = rel;
                _last = rel;
                _drawingEdit = true;
                Invalidate();
                return;
            }

            PushWorkUndo();
            _drawingEdit = true;
            _p1 = rel;
            _p2 = rel;
            _last = rel;

            if (_tool == EditorTool.Pen) DrawPen(_last, rel);
            else if (_tool == EditorTool.Mosaic) PixelateAt(rel);
            else if (_tool == EditorTool.Eraser && !_eraserBoxMode) DrawEraser(rel);

            Invalidate();
        }

        private void EditMouseMove(MouseEventArgs e)
        {
            if (_work == null) return;
            _cursor = e.Location;

            if (_editResizing)
            {
                int dx = e.X - _editResizePoint.X;
                int dy = e.Y - _editResizePoint.Y;
                Rectangle r = ResizeRect(_editResizeSourceSel, _editResizeHandle, dx, dy);
                r = ClampSelection(r);
                if (r == _sel) return;

                // 拖动过程只更新选区矩形并做拉伸预览（DrawEditScene 里处理），
                // 不做位图重采样，松手时由 FinishEditResize 一次性重采样，
                // 避免每帧克隆大位图导致的卡顿和面板拖影。
                _sel = r;
                Invalidate();
                return;
            }

            if (_layerRotating)
            {
                UpdateLayerRotate(e.Location);
                return;
            }

            if (_layerResizing)
            {
                UpdateLayerResize(e.Location);
                return;
            }

            if (_layerDragging && _selectedLayer != null)
            {
                int dx = e.X - _layerDragPoint.X;
                int dy = e.Y - _layerDragPoint.Y;
                _selectedLayer.Bounds = new Rectangle(
                    _layerDragStartBounds.X + dx,
                    _layerDragStartBounds.Y + dy,
                    _layerDragStartBounds.Width,
                    _layerDragStartBounds.Height);
                RebuildWorkFromLayers();
                Invalidate();
                return;
            }

            if (_selDragging)
            {
                int dx = e.X - _selDragPoint.X;
                int dy = e.Y - _selDragPoint.Y;
                Rectangle r = new Rectangle(
                    _selDragStartRect.X + dx,
                    _selDragStartRect.Y + dy,
                    _selDragStartRect.Width,
                    _selDragStartRect.Height);
                r = ClampSelection(r);
                _sel = r;
                PositionToolbar();
                UpdateEditCursor(e.Location);
                Invalidate();
                return;
            }

            Point rel = ClampWork(new Point(e.Location.X - _sel.Left, e.Location.Y - _sel.Top));

            if (_shiftLineActive)
            {
                _shiftLineCurrent = ConstrainAxisPoint(_shiftLineAnchor, rel);
                _p2 = _shiftLineCurrent;
                Invalidate();
                return;
            }

            if (_tool == EditorTool.Highlight && !_markerBrushMode)
            {
                if (_markerLineActive)
                {
                    _markerLineCurrent = rel;
                    if (IsShiftDown() && e.Button == MouseButtons.Left)
                    {
                        int sdx = _markerLineCurrent.X - _markerLineAnchor.X;
                        int sdy = _markerLineCurrent.Y - _markerLineAnchor.Y;
                        if (sdx * sdx + sdy * sdy >= 9) _markerLineShiftStarted = true;
                        _markerLineCurrent = ConstrainAxisPoint(_markerLineAnchor, rel);
                        Invalidate();
                        return;
                    }
                    if (e.Button == MouseButtons.Left)
                    {
                        if (!_markerLineDragStarted)
                        {
                            int dx0 = rel.X - _markerLineDragLast.X;
                            int dy0 = rel.Y - _markerLineDragLast.Y;
                            if (dx0 * dx0 + dy0 * dy0 >= 9)
                            {
                                if (!_markerLineStarted)
                                {
                                    PushWorkUndo();
                                    _markerLineStarted = true;
                                }
                                EnsureMarkerLayer();
                                DrawMarkerLayerLine(_markerLineAnchor, rel);
                                _markerLineDragStarted = true;
                                _markerLineDragLast = rel;
                                _markerLineAnchor = rel;
                            }
                        }
                        else
                        {
                            int dx = rel.X - _markerLineDragLast.X;
                            int dy = rel.Y - _markerLineDragLast.Y;
                            if (dx * dx + dy * dy >= 9)
                            {
                                EnsureMarkerLayer();
                                DrawMarkerLayerLine(_markerLineDragLast, rel);
                                _markerLineDragLast = rel;
                                _markerLineAnchor = rel;
                            }
                        }
                    }
                    Invalidate();
                }
                return;
            }

            if (_tool == EditorTool.Pen && _penLineMode)
            {
                _penLineCurrent = IsShiftDown() ? ConstrainAxisPoint(_penLineAnchor, rel) : rel;
                if (_penLineActive) Invalidate();
                return;
            }

            if (IsArrowTool(_tool))
            {
                if (_curveAdjusting)
                {
                    UpdateCurveBend(rel);
                    return;
                }
                if (_arrowPending)
                {
                    _arrowCurrent = IsShiftDown() ? ConstrainAxisPoint(_arrowAnchor, rel) : rel;
                    if (_curveAdjusting && IsShiftDown()) _curveBend = 0f;
                    Invalidate();
                    return;
                }
            }

            if (!_drawingEdit)
            {
                UpdateEditCursor(e.Location);
                Invalidate();
                return;
            }

            _p2 = rel;

            if (_tool == EditorTool.Pen)
            {
                DrawPen(_last, rel);
                _last = rel;
            }
            else if (_tool == EditorTool.Highlight)
            {
                DrawMarkerLayerLine(_last, rel);
                _last = rel;
            }
            else if (_tool == EditorTool.Mosaic)
            {
                PixelateAt(rel);
            }
            else if (_tool == EditorTool.Eraser)
            {
                if (!_eraserBoxMode)
                {
                    DrawEraserLine(_last, rel);
                    _last = rel;
                }
            }

            Invalidate();
        }

        private void EditMouseUp(MouseEventArgs e)
        {
            if (_work == null) return;
            if (e.Button != MouseButtons.Left) return;

            if (_editResizing)
            {
                FinishEditResize(e.Location);
                return;
            }

            if (_layerRotating)
            {
                EndLayerRotate();
                return;
            }

            if (_layerResizing)
            {
                _layerResizing = false;
                _layerResizeHandle = -1;
                Capture = false;
                RefreshLayerPanel();
                Invalidate();
                return;
            }

            if (_layerDragging)
            {
                _layerDragging = false;
                Cursor = Cursors.Default;
                RefreshLayerPanel();
                Invalidate();
                return;
            }

            if (_selDragging)
            {
                _selDragging = false;
                Capture = false;
                int dx = _sel.Left - _selDragStartRect.Left;
                int dy = _sel.Top - _selDragStartRect.Top;
                if (dx != 0 || dy != 0)
                {
                    // 只移动选框：图层保持屏幕位置钉住不动，因此相对新选框反向平移；
                    // 底图从冻结屏幕重新采样，画面内容原样留在屏幕上。
                    foreach (AnnotLayer layer in _layers)
                        layer.Bounds = new Rectangle(layer.Bounds.X - dx, layer.Bounds.Y - dy,
                            layer.Bounds.Width, layer.Bounds.Height);
                    ResampleWorkAndBase();
                    SelectedScreenRect = new Rectangle(
                        SelectedScreenRect.X + dx,
                        SelectedScreenRect.Y + dy,
                        SelectedScreenRect.Width,
                        SelectedScreenRect.Height);
                    // 旧画面基线已作废：撤销栈里的快照与当前图层位置不再对应，清空。
                    foreach (Bitmap b in _editUndo) b.Dispose();
                    _editUndo.Clear();
                    _editUndoLayers.Clear();
                    foreach (Bitmap b in _editRedo) b.Dispose();
                    _editRedo.Clear();
                    _editRedoLayers.Clear();
                    if (_actionBefore != null)
                    {
                        _actionBefore.Dispose();
                        _actionBefore = null;
                    }
                    PositionToolbar();
                }
                UpdateEditCursor(e.Location);
                Invalidate();
                return;
            }

            if (IsArrowTool(_tool) && _arrowGesture)
            {
                FinishArrowGesture(e.Location);
                return;
            }

            if (_shiftLineActive)
            {
                FinishShiftLine(e.Location);
                return;
            }

            if (!_drawingEdit) return;

            _drawingEdit = false;
            Point rel = ClampWork(new Point(e.Location.X - _sel.Left, e.Location.Y - _sel.Top));

            if (_tool == EditorTool.Highlight)
            {
                if (_markerBrushMode)
                {
                    CommitMarkerLayer();
                    Invalidate();
                    return;
                }

                if (!_markerLineActive) return;

                _markerLineCurrent = rel;
                if (_markerLineShiftStarted)
                {
                    _markerLineCurrent = ConstrainAxisPoint(_markerLineAnchor, rel);
                    int sdx = _markerLineCurrent.X - _markerLineAnchor.X;
                    int sdy = _markerLineCurrent.Y - _markerLineAnchor.Y;
                    if (sdx * sdx + sdy * sdy >= 4)
                    {
                        if (!_markerLineStarted)
                        {
                            PushWorkUndo();
                            _markerLineStarted = true;
                        }
                        EnsureMarkerLayer();
                        DrawMarkerLayerLine(_markerLineAnchor, _markerLineCurrent);
                    }
                    FinalizeMarkerLayer();
                    ResetMarkerLineState();
                    Invalidate();
                    return;
                }
                if (_markerLineDragStarted)
                {
                    // 拖动结束立即收笔，不再留下新的折线锚点。
                    FinalizeMarkerLayer();
                    ResetMarkerLineState();
                    Invalidate();
                    return;
                }
                int dx = _markerLineCurrent.X - _markerLineAnchor.X;
                int dy = _markerLineCurrent.Y - _markerLineAnchor.Y;
                if (dx * dx + dy * dy >= 4)
                {
                    if (!_markerLineStarted)
                    {
                        PushWorkUndo();
                        _markerLineStarted = true;
                    }
                    EnsureMarkerLayer();
                    DrawMarkerLayerLine(_markerLineAnchor, _markerLineCurrent);
                    _markerLineAnchor = _markerLineCurrent;
                }
                Invalidate();
                return;
            }

            if (_tool == EditorTool.Pen && _penLineMode)
            {
                if (!_penLineActive) return;

                _penLineCurrent = IsShiftDown() ? ConstrainAxisPoint(_penLineAnchor, rel) : rel;
                int dx = _penLineCurrent.X - _penLineAnchor.X;
                int dy = _penLineCurrent.Y - _penLineAnchor.Y;
                if (dx * dx + dy * dy >= 4)
                {
                    if (!_penLineStarted)
                    {
                        PushWorkUndo();
                        _penLineStarted = true;
                    }
                    DrawPen(_penLineAnchor, _penLineCurrent);
                    _penLineAnchor = _penLineCurrent;
                }
                Invalidate();
                return;
            }

            _p2 = rel;
            Point p2 = ConstrainShapePoint(_p1, _p2);

            if (_tool == EditorTool.Eraser)
            {
                if (_eraserBoxMode) CommitEraserBox(_p1, p2);
                Invalidate();
                return;
            }

            using (Graphics g = Graphics.FromImage(_work))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen pen = new Pen(_ink, _width))
                using (SolidBrush fill = new SolidBrush(_ink))
                {
                    ApplyStroke(pen, StrokeForTool(_tool));

                    Rectangle rect = new Rectangle(
                        Math.Min(_p1.X, p2.X), Math.Min(_p1.Y, p2.Y),
                        Math.Abs(_p1.X - p2.X), Math.Abs(_p1.Y - p2.Y));

                    if (_tool == EditorTool.Rect && rect.Width > 1 && rect.Height > 1)
                    {
                        if (_shapeFill) g.FillRectangle(fill, rect);
                        g.DrawRectangle(pen, rect);
                    }
                    else if (_tool == EditorTool.Ellipse && rect.Width > 1 && rect.Height > 1)
                    {
                        if (_shapeFill) g.FillEllipse(fill, rect);
                        g.DrawEllipse(pen, rect);
                    }
                    else if (_tool == EditorTool.RoundRect && rect.Width > 1 && rect.Height > 1)
                    {
                        using (GraphicsPath path = RoundRectPath(rect, Math.Max(6f, _width * 3f)))
                        {
                            if (_shapeFill) g.FillPath(fill, path);
                            g.DrawPath(pen, path);
                        }
                    }
                    else if (_tool == EditorTool.Arrow)
                        DrawInlineArrow(g, pen, _p1, p2, false);
                    else if (_tool == EditorTool.DoubleArrow)
                        DrawInlineArrow(g, pen, _p1, p2, true);
                    else if (_tool == EditorTool.ReverseArrow)
                        DrawInlineArrow(g, pen, p2, _p1, false);
                    else if (_tool == EditorTool.CurvedArrow)
                        DrawInlineCurvedArrow(g, pen, _p1, p2);
                    else if (_tool == EditorTool.Line)
                        g.DrawLine(pen, _p1, p2);
                }
            }

            Invalidate();
        }

        private int HitEdge(Point p)
        {
            const int tol = 5;
            if (Math.Abs(p.X - _sel.Left) <= tol && p.Y >= _sel.Top - tol && p.Y <= _sel.Bottom + tol) return 7;
            if (Math.Abs(p.X - _sel.Right) <= tol && p.Y >= _sel.Top - tol && p.Y <= _sel.Bottom + tol) return 3;
            if (Math.Abs(p.Y - _sel.Top) <= tol && p.X >= _sel.Left - tol && p.X <= _sel.Right + tol) return 1;
            if (Math.Abs(p.Y - _sel.Bottom) <= tol && p.X >= _sel.Left - tol && p.X <= _sel.Right + tol) return 5;
            return -1;
        }

        private static Cursor CursorForHandle(int handle)
        {
            switch (handle)
            {
                case 0: case 4: return Cursors.SizeNWSE;
                case 2: case 6: return Cursors.SizeNESW;
                case 1: case 5: return Cursors.SizeNS;
                case 3: case 7: return Cursors.SizeWE;
                case 8: return Cursors.Hand;
            }
            return Cursors.Default;
        }

        private void UpdateEditCursor(Point p)
        {
            if (_textInput != null)
            {
                Cursor = Cursors.IBeam;
                return;
            }

            if (_tool == EditorTool.Mouse && _cursorActive)
            {
                int layerHandle = HitLayerHandle(p);
                if (layerHandle >= 0)
                {
                    Cursor = CursorForHandle(layerHandle);
                    return;
                }
            }

            int hit = HitHandle(p);
            if (hit < 0) hit = HitEdge(p);
            if (hit >= 0)
            {
                Cursor = CursorForHandle(hit);
                return;
            }

            if (_tool == EditorTool.Mouse)
            {
                if (_layerDragging) Cursor = Cursors.SizeAll;
                else if (_selDragging) Cursor = Cursors.SizeAll;
                else if (_layerRotating) Cursor = Cursors.Hand;
                else if (_layerResizing) Cursor = CursorForHandle(_layerResizeHandle);
                else if (_cursorActive && HitLayer(p) != null) Cursor = Cursors.Hand;
                else if (_cursorActive && HitLayerBounds(p) != null) Cursor = Cursors.Hand;
                else if (_sel.Contains(p)) Cursor = Cursors.SizeAll;
                else Cursor = Cursors.Default;
                return;
            }

            Cursor = _sel.Contains(p) && _tool != EditorTool.Text ? Cursors.Cross : Cursors.Default;
        }

        private void BeginEditResize(int handle, Point point)
        {
            if (_work == null) return;
            if (_editResizing)
            {
                if (_editResizeSourceWork != null) _editResizeSourceWork.Dispose();
            }

            _editResizing = true;
            _editResizeHandle = handle;
            _editResizeSourceSel = _sel;
            _editResizeSourceWork = (Bitmap)_work.Clone();
            _editResizePoint = point;
            _drawingEdit = false;
            HideEditChrome();
            Capture = true;
            Cursor = CursorForHandle(handle);
        }

        private void FinishEditResize(Point p)
        {
            Bitmap source = _editResizeSourceWork;
            _editResizeSourceWork = null;
            _editResizing = false;
            _editResizeHandle = -1;
            Capture = false;

            // 松手时一次性重采样：把拖动开始时的画面贴合到最终选区。
            if (source != null && _sel != _editResizeSourceSel)
                ApplySelectionBitmap(_sel, _editResizeSourceSel, source);
            if (source != null) source.Dispose();

            ShowEditChrome();
            UpdateEditCursor(p);
            Invalidate();
        }

        private Rectangle ClampSelection(Rectangle r)
        {
            int min = 8;
            int w = _screen != null ? _screen.Width : ClientSize.Width;
            int h = _screen != null ? _screen.Height : ClientSize.Height;

            int left = Math.Max(0, Math.Min(r.Left, w - min));
            int top = Math.Max(0, Math.Min(r.Top, h - min));
            int right = Math.Max(left + min, Math.Min(r.Right, w));
            int bottom = Math.Max(top + min, Math.Min(r.Bottom, h));

            return new Rectangle(left, top, right - left, bottom - top);
        }

        private void ResizeSelectionByClick(Point p)
        {
            bool leftOut = p.X < _sel.Left;
            bool rightOut = p.X > _sel.Right;
            bool topOut = p.Y < _sel.Top;
            bool bottomOut = p.Y > _sel.Bottom;

            Rectangle r = _sel;
            if (leftOut && topOut)
            {
                r.X = p.X;
                r.Y = p.Y;
                r.Width = _sel.Right - r.X;
                r.Height = _sel.Bottom - r.Y;
            }
            else if (rightOut && topOut)
            {
                r.Y = p.Y;
                r.Width = p.X - _sel.Left;
                r.Height = _sel.Bottom - r.Y;
            }
            else if (leftOut && bottomOut)
            {
                r.X = p.X;
                r.Width = _sel.Right - r.X;
                r.Height = p.Y - _sel.Top;
            }
            else if (rightOut && bottomOut)
            {
                r.Width = p.X - _sel.Left;
                r.Height = p.Y - _sel.Top;
            }
            else if (leftOut)
            {
                r.X = p.X;
                r.Width = _sel.Right - r.X;
            }
            else if (rightOut)
            {
                r.Width = p.X - _sel.Left;
            }
            else if (topOut)
            {
                r.Y = p.Y;
                r.Height = _sel.Bottom - r.Y;
            }
            else if (bottomOut)
            {
                r.Height = p.Y - _sel.Top;
            }
            else return;

            r = ClampSelection(r);
            if (r == _sel) return;

            Bitmap source = (Bitmap)_work.Clone();
            HideEditChrome(false);
            ApplySelectionBitmap(r, _sel, source);
            source.Dispose();
            ShowEditChrome(false);
            UpdateEditCursor(p);
        }

        private void ApplySelectionBitmap(Rectangle newSel, Rectangle sourceSel, Bitmap sourceWork)
        {
            if (_screen == null || sourceWork == null) return;
            if (newSel.Width < 8 || newSel.Height < 8) return;
            if (newSel.Width > _screen.Width || newSel.Height > _screen.Height) return;

            Bitmap next = _screen.Clone(newSel, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(next))
            {
                g.CompositingMode = CompositingMode.SourceOver;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.DrawImageUnscaled(sourceWork, sourceSel.X - newSel.X, sourceSel.Y - newSel.Y);
            }

            Bitmap oldWork = _work;
            Bitmap oldBase = _base;
            _work = next;
            _base = _screen.Clone(newSel, PixelFormat.Format32bppArgb);
            _sel = newSel;
            SelectedScreenRect = new Rectangle(
                newSel.X + _screenBounds.X, newSel.Y + _screenBounds.Y,
                newSel.Width, newSel.Height);
            int shiftX = sourceSel.X - newSel.X;
            int shiftY = sourceSel.Y - newSel.Y;
            foreach (AnnotLayer layer in _layers)
            {
                layer.Bounds = new Rectangle(layer.Bounds.X + shiftX,
                    layer.Bounds.Y + shiftY,
                    layer.Bounds.Width, layer.Bounds.Height);
            }
            if (oldWork != null) oldWork.Dispose();
            if (oldBase != null) oldBase.Dispose();

            if (_editUndo.Count > 0 || _editRedo.Count > 0)
                ClearEditHistory();

            PositionToolbar();
            Invalidate();
        }

        private void ClearEditHistory()
        {
            foreach (Bitmap b in _editUndo) b.Dispose();
            foreach (Bitmap b in _editRedo) b.Dispose();
            _editUndo.Clear();
            _editRedo.Clear();
            _editUndoLayers.Clear();
            _editRedoLayers.Clear();
            UpdateToolButtons();
        }

        private Point ClampWork(Point p)
        {
            if (_work == null) return p;
            return new Point(
                Math.Max(0, Math.Min(_work.Width - 1, p.X)),
                Math.Max(0, Math.Min(_work.Height - 1, p.Y)));
        }

        private static Point OffsetPoint(Point p, Point offset)
        {
            return new Point(p.X + offset.X, p.Y + offset.Y);
        }

        private int HighlightWidth { get { return Math.Max(6, _width * 4); } }

        private bool IsShiftDown()
        {
            return (ModifierKeys & Keys.Shift) == Keys.Shift;
        }

        private bool CanShiftStraightLine(EditorTool tool)
        {
            // 记号笔（折线/画笔两种模式）、画笔（折线/自由两种模式）和橡皮擦
            // 都支持按住 Shift 锁定水平或垂直方向。
            if (tool == EditorTool.Highlight) return true;
            if (tool == EditorTool.Pen) return true;
            return tool == EditorTool.Eraser;
        }

        private static Point ConstrainAxisPoint(Point anchor, Point p)
        {
            int dx = p.X - anchor.X;
            int dy = p.Y - anchor.Y;
            if (Math.Abs(dx) >= Math.Abs(dy))
                return new Point(p.X, anchor.Y);
            return new Point(anchor.X, p.Y);
        }

        private static Point ConstrainSquarePoint(Point anchor, Point p)
        {
            int dx = p.X - anchor.X;
            int dy = p.Y - anchor.Y;
            int size = Math.Max(Math.Abs(dx), Math.Abs(dy));
            int sx = dx < 0 ? -1 : 1;
            int sy = dy < 0 ? -1 : 1;
            return new Point(anchor.X + sx * size, anchor.Y + sy * size);
        }

        private Point ConstrainShapePoint(Point anchor, Point p)
        {
            if (!IsShiftDown()) return p;
            if (_tool == EditorTool.Rect || _tool == EditorTool.Ellipse || _tool == EditorTool.RoundRect)
                return ConstrainSquarePoint(anchor, p);
            if (_tool == EditorTool.Line)
                return ConstrainAxisPoint(anchor, p);
            return p;
        }

        private void BeginShiftLine(Point rel)
        {
            PushWorkUndo();
            _shiftLineActive = true;
            _shiftLineAnchor = rel;
            _shiftLineCurrent = rel;
            _p1 = rel;
            _p2 = rel;
            _last = rel;
            _drawingEdit = true;
            if (_tool == EditorTool.Highlight) EnsureMarkerLayer();
            Invalidate();
        }

        private void FinishShiftLine(Point client)
        {
            Point rel = ClampWork(new Point(client.X - _sel.Left, client.Y - _sel.Top));
            Point end = ConstrainAxisPoint(_shiftLineAnchor, rel);

            if (_tool == EditorTool.Pen)
                DrawPen(_shiftLineAnchor, end);
            else if (_tool == EditorTool.Eraser)
                DrawEraserLine(_shiftLineAnchor, end);
            else if (_tool == EditorTool.Highlight)
            {
                // 记号笔无论折线模式还是画笔模式，Shift 拖动都只画一条
                // 水平/垂直高亮线，松开鼠标立即收笔，不留下新锚点。
                EnsureMarkerLayer();
                DrawMarkerLayerLine(_shiftLineAnchor, end);
                FinalizeMarkerLayer();
                ResetMarkerLineState();
            }

            _shiftLineActive = false;
            _shiftLineAnchor = Point.Empty;
            _shiftLineCurrent = Point.Empty;
            _drawingEdit = false;
            Invalidate();
        }

        private void DrawShiftLinePreview(Graphics g)
        {
            if (!_shiftLineActive) return;

            Point a = OffsetPoint(_shiftLineAnchor, _sel.Location);
            Point b = OffsetPoint(_shiftLineCurrent, _sel.Location);
            int width = _tool == EditorTool.Highlight
                ? HighlightWidth
                : (_tool == EditorTool.Eraser ? Math.Max(7, _width * 3) : _width);
            Color color;
            if (_tool == EditorTool.Highlight)
                color = Color.FromArgb(95, _ink.R, _ink.G, _ink.B);
            else if (_tool == EditorTool.Eraser)
                color = Color.FromArgb(150, 120, 120, 126);
            else
                color = Color.FromArgb(95, _ink.R, _ink.G, _ink.B);

            using (Pen p = new Pen(color, width))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                if (_tool == EditorTool.Eraser) p.DashStyle = DashStyle.Dash;
                if (a != b) g.DrawLine(p, a, b);
            }

            if (a == b)
            {
                int r = Math.Max(2, width / 2);
                using (SolidBrush br = new SolidBrush(color))
                    g.FillEllipse(br, a.X - r, a.Y - r, r * 2, r * 2);
            }
        }

        private void DrawPen(Point a, Point b)
        {
            using (Graphics g = Graphics.FromImage(_work))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen p = new Pen(_ink, _width))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    p.LineJoin = LineJoin.Round;
                    ApplyStroke(p, _penStroke);
                    if (a == b)
                    {
                        float r = _width / 2f;
                        using (SolidBrush br = new SolidBrush(_ink))
                            g.FillEllipse(br, a.X - r, a.Y - r, _width, _width);
                    }
                    else
                    {
                        g.DrawLine(p, a, b);
                    }
                }
            }
        }

        private void EnsureMarkerLayer()
        {
            if (_work == null) return;
            if (_markerLayer != null &&
                _markerLayer.Width == _work.Width && _markerLayer.Height == _work.Height)
                return;

            DisposeMarkerLayer();
            _markerLayer = new Bitmap(_work.Width, _work.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(_markerLayer))
                g.Clear(Color.Transparent);
        }

        private void DisposeMarkerLayer()
        {
            if (_markerLayer == null) return;
            _markerLayer.Dispose();
            _markerLayer = null;
        }

        private void DrawMarkerLayerLine(Point a, Point b)
        {
            if (_markerLayer == null) return;
            using (Graphics g = Graphics.FromImage(_markerLayer))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color c = Color.FromArgb(255, _ink.R, _ink.G, _ink.B);
                using (Pen p = new Pen(c, HighlightWidth))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    p.LineJoin = LineJoin.Round;
                    ApplyStroke(p, _markerStroke);
                    if (a == b)
                    {
                        float r = HighlightWidth / 2f;
                        using (SolidBrush br = new SolidBrush(c))
                            g.FillEllipse(br, a.X - r, a.Y - r, HighlightWidth, HighlightWidth);
                    }
                    else
                    {
                        g.DrawLine(p, a, b);
                    }
                }
            }
        }

        private void DrawMarkerLayerAt(Graphics g, Rectangle dest, float alpha)
        {
            if (_markerLayer == null) return;
            using (ImageAttributes attrs = new ImageAttributes())
            {
                ColorMatrix cm = new ColorMatrix();
                cm.Matrix33 = alpha;
                attrs.SetColorMatrix(cm);
                g.DrawImage(_markerLayer, dest,
                    0, 0, _markerLayer.Width, _markerLayer.Height,
                    GraphicsUnit.Pixel, attrs);
            }
        }

        private void CommitMarkerLayer()
        {
            if (_markerLayer == null || _work == null) return;
            using (Graphics g = Graphics.FromImage(_work))
            {
                g.CompositingMode = CompositingMode.SourceOver;
                DrawMarkerLayerAt(g, new Rectangle(0, 0, _work.Width, _work.Height), 80f / 255f);
            }
            DisposeMarkerLayer();
        }

        private void FinalizeMarkerLayer()
        {
            if (_markerLayer != null) CommitMarkerLayer();
        }

        private void ResetMarkerLineState()
        {
            _markerLineActive = false;
            _markerLineStarted = false;
            _markerLineDragStarted = false;
            _markerLineShiftStarted = false;
            _markerLineAnchor = Point.Empty;
            _markerLineCurrent = Point.Empty;
            _markerLineDragLast = Point.Empty;
        }

        private void ResetShiftLineState()
        {
            _shiftLineActive = false;
            _shiftLineAnchor = Point.Empty;
            _shiftLineCurrent = Point.Empty;
        }

        private void ResetPenLineState()
        {
            _penLineActive = false;
            _penLineStarted = false;
            _penLineAnchor = Point.Empty;
            _penLineCurrent = Point.Empty;
        }

        private void EndMarkerInteraction()
        {
            FinalizeMarkerLayer();
            ResetMarkerLineState();
            ResetPenLineState();
            ResetShiftLineState();
            if (_curveAdjusting)
                CommitCurvePreview();
            else
                EndArrowInteraction();
            _drawingEdit = false;
            EndAnnotationAction();
        }

        private bool TryEndActiveLine()
        {
            bool ended = false;
            if (_markerLineActive)
            {
                FinalizeMarkerLayer();
                ResetMarkerLineState();
                ended = true;
            }
            if (_penLineActive)
            {
                ResetPenLineState();
                ended = true;
            }
            if (_shiftLineActive)
            {
                ResetShiftLineState();
                ended = true;
            }
            if (ended)
            {
                _drawingEdit = false;
                EndAnnotationAction();
                Invalidate();
            }
            return ended;
        }

        private static bool IsArrowTool(EditorTool tool)
        {
            return tool == EditorTool.Arrow || tool == EditorTool.DoubleArrow ||
                   tool == EditorTool.ReverseArrow || tool == EditorTool.CurvedArrow;
        }

        private void BeginArrowGesture(Point rel)
        {
            _arrowGesture = true;
            _arrowCurrent = rel;
            if (!_arrowPending)
            {
                _arrowPending = true;
                _arrowAnchor = rel;
            }
            _drawingEdit = false;
            Invalidate();
        }

        private void FinishArrowGesture(Point client)
        {
            Point rel = ClampWork(new Point(client.X - _sel.Left, client.Y - _sel.Top));
            _arrowCurrent = IsShiftDown() ? ConstrainAxisPoint(_arrowAnchor, rel) : rel;
            _arrowGesture = false;

            int dx = _arrowCurrent.X - _arrowAnchor.X;
            int dy = _arrowCurrent.Y - _arrowAnchor.Y;
            bool hasLength = dx * dx + dy * dy >= 16;

            if (!hasLength)
            {
                // 第一次点击只落锚点；鼠标移动时预览，不落笔。
                Invalidate();
                return;
            }

            if (_tool == EditorTool.CurvedArrow)
            {
                // 两次落点后先进入弧度调整，不立刻写入 _work；第三次点击确认。
                _curveAdjusting = true;
                _curveBend = 0.34f;
                _arrowPending = false;
                Invalidate();
                return;
            }

            PushWorkUndo();
            using (Graphics g = Graphics.FromImage(_work))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen pen = new Pen(_ink, _width))
                {
                    ApplyStroke(pen, _arrowStroke);
                    DrawArrowShape(g, pen, _arrowAnchor, _arrowCurrent);
                }
            }

            ResetArrowState();
            Invalidate();
        }

        private void DrawArrowShape(Graphics g, Pen pen, Point a, Point b)
        {
            if (_tool == EditorTool.Arrow) DrawInlineArrow(g, pen, a, b, false);
            else if (_tool == EditorTool.DoubleArrow) DrawInlineArrow(g, pen, a, b, true);
            else if (_tool == EditorTool.ReverseArrow) DrawInlineArrow(g, pen, b, a, false);
            else if (_tool == EditorTool.CurvedArrow) DrawInlineCurvedArrow(g, pen, a, b, _curveBend);
        }

        private void CommitCurvePreview()
        {
            if (!_curveAdjusting || _work == null) return;

            PushWorkUndo();
            using (Graphics g = Graphics.FromImage(_work))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen pen = new Pen(_ink, _width))
                {
                    ApplyStroke(pen, _arrowStroke);
                    DrawInlineCurvedArrow(g, pen, _arrowAnchor, _arrowCurrent, _curveBend);
                }
            }

            ResetArrowState();
            EndAnnotationAction();
            Invalidate();
        }

        private void UpdateCurveBend(Point pointer)
        {
            if (IsShiftDown())
            {
                _curveBend = 0f;
                Invalidate();
                return;
            }

            float dx = _arrowCurrent.X - _arrowAnchor.X;
            float dy = _arrowCurrent.Y - _arrowAnchor.Y;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 8f) return;

            float nx = -dy / len;
            float ny = dx / len;
            float mx = (_arrowAnchor.X + _arrowCurrent.X) / 2f;
            float my = (_arrowAnchor.Y + _arrowCurrent.Y) / 2f;
            float offset = (pointer.X - mx) * nx + (pointer.Y - my) * ny;
            _curveBend = Math.Max(-1.1f, Math.Min(1.1f, offset / len));
            Invalidate();
        }

        private void ResetArrowState()
        {
            _arrowPending = false;
            _arrowGesture = false;
            _curveAdjusting = false;
            _arrowAnchor = Point.Empty;
            _arrowCurrent = Point.Empty;
        }

        private void EndArrowInteraction()
        {
            ResetArrowState();
            Invalidate();
        }

        private void DrawArrowPreview(Graphics g)
        {
            if (!IsArrowTool(_tool) || (!_arrowPending && !_curveAdjusting)) return;

            Point a = OffsetPoint(_arrowAnchor, _sel.Location);
            Point b = OffsetPoint(_arrowCurrent, _sel.Location);
            using (Pen p = new Pen(_ink, _width))
            {
                ApplyStroke(p, _arrowStroke);
                if (a != b)
                {
                    if (_curveAdjusting)
                        DrawInlineCurvedArrow(g, p, a, b, _curveBend);
                    else
                        DrawArrowShape(g, p, a, b);
                }
            }

            // 已落下的第一个点：白圈 + 墨色点，提示还可以点第二处完成箭头。
            int r = 5;
            using (SolidBrush br = new SolidBrush(Color.FromArgb(235, _ink)))
                g.FillEllipse(br, a.X - 3, a.Y - 3, 6, 6);
            using (Pen ring = new Pen(Color.White, 1.5f))
                g.DrawEllipse(ring, a.X - r, a.Y - r, r * 2, r * 2);
        }

        private void DrawMarkerLinePreview(Graphics g)
        {
            if (_tool != EditorTool.Highlight || _markerBrushMode || !_markerLineActive) return;

            Point a = OffsetPoint(_markerLineAnchor, _sel.Location);
            Point b = OffsetPoint(_markerLineCurrent, _sel.Location);
            Color c = Color.FromArgb(80, _ink.R, _ink.G, _ink.B);
            using (Pen p = new Pen(c, HighlightWidth))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                ApplyStroke(p, _markerStroke);
                if (a != b && !_markerLineDragStarted) g.DrawLine(p, a, b);
            }

            // 当前锚点：白圈 + 墨色点，明确提示下一次点击会从这里连线。
            int r = 5;
            using (SolidBrush br = new SolidBrush(Color.FromArgb(235, _ink)))
                g.FillEllipse(br, a.X - 3, a.Y - 3, 6, 6);
            using (Pen ring = new Pen(Color.White, 1.5f))
                g.DrawEllipse(ring, a.X - r, a.Y - r, r * 2, r * 2);
        }

        private void DrawPenLinePreview(Graphics g)
        {
            if (_tool != EditorTool.Pen || !_penLineMode || !_penLineActive) return;

            Point a = OffsetPoint(_penLineAnchor, _sel.Location);
            Point b = OffsetPoint(_penLineCurrent, _sel.Location);
            Color c = Color.FromArgb(95, _ink.R, _ink.G, _ink.B);
            using (Pen p = new Pen(c, _width))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                ApplyStroke(p, _penStroke);
                if (a != b) g.DrawLine(p, a, b);
            }

            int r = 5;
            using (SolidBrush br = new SolidBrush(Color.FromArgb(235, _ink)))
                g.FillEllipse(br, a.X - 3, a.Y - 3, 6, 6);
            using (Pen ring = new Pen(Color.White, 1.5f))
                g.DrawEllipse(ring, a.X - r, a.Y - r, r * 2, r * 2);
        }

        private void DrawHighlight(Point a, Point b)
        {
            // 兼容旧入口；高亮笔画统一走 _markerLayer，避免半透明笔迹反复叠加。
            EnsureMarkerLayer();
            DrawMarkerLayerLine(a, b);
        }

        private void DrawEraser(Point p)
        {
            DrawEraserLine(p, p);
        }

        private void DrawEraserLine(Point a, Point b)
        {
            if (_work == null || _base == null) return;

            int radius = Math.Max(7, _width * 3);
            int dx = b.X - a.X;
            int dy = b.Y - a.Y;
            int steps = Math.Max(1, (int)(Math.Sqrt(dx * dx + dy * dy) / Math.Max(2, radius / 2)));

            using (GraphicsPath clip = new GraphicsPath())
            {
                // Alternate 填充会让重叠圆的交集变成洞，大笔刷时出现断点；Winding 才是实体并集。
                clip.FillMode = FillMode.Winding;
                for (int i = 0; i <= steps; i++)
                {
                    int x = a.X + dx * i / steps;
                    int y = a.Y + dy * i / steps;
                    clip.AddEllipse(x - radius, y - radius, radius * 2, radius * 2);
                }

                using (Graphics g = Graphics.FromImage(_work))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.SetClip(clip, CombineMode.Replace);
                    g.DrawImageUnscaled(_base, 0, 0);
                    g.ResetClip();
                }
            }
        }

        private void PixelateAt(Point p)
        {
            int brush = Math.Max(16, _width * 8);
            Rectangle area = new Rectangle(p.X - brush / 2, p.Y - brush / 2, brush, brush);
            area.Intersect(new Rectangle(0, 0, _work.Width, _work.Height));
            if (area.Width < 6 || area.Height < 6) return;

            int block = 8;
            int smallW = Math.Max(1, area.Width / block);
            int smallH = Math.Max(1, area.Height / block);

            using (Bitmap small = new Bitmap(smallW, smallH))
            {
                using (Graphics gs = Graphics.FromImage(small))
                {
                    gs.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    gs.DrawImage(_work, new Rectangle(0, 0, smallW, smallH), area, GraphicsUnit.Pixel);
                }
                using (Graphics g = Graphics.FromImage(_work))
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(small, area);
                }
            }
        }

        private void DrawNumber(Point p)
        {
            int r = Math.Max(10, _width * 4);
            using (Graphics g = Graphics.FromImage(_work))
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
        }

        private void ShowTextInput(Point client)
        {
            if (_textInput != null) CommitText();
            _textPos = new Point(client.X - _sel.Left, client.Y - _sel.Top);

            // 真正显示的文字由 DrawTextEditor 直接画在画面上，这个 1×1 的 TextBox
            // 只负责接键盘和输入法，不再出现额外的输入框和阴影。
            TextBox tb = new TextBox();
            tb.Font = new Font("Microsoft YaHei", 12f);
            tb.BorderStyle = BorderStyle.None;
            tb.AutoSize = false;
            tb.TabStop = false;
            tb.ImeMode = ImeMode.On;
            tb.Size = new Size(1, 1);
            tb.Location = client;
            try
            {
                Point pixel = ClampWork(_textPos);
                Color behind = _work.GetPixel(pixel.X, pixel.Y);
                tb.BackColor = behind;
                tb.ForeColor = behind;
            }
            catch
            {
                tb.BackColor = Color.White;
            }

            tb.TextChanged += delegate
            {
                _caretOn = true;
                Invalidate();
            };
            tb.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                {
                    e.SuppressKeyPress = true;
                    RemoveTextInput(false);
                }
                else if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    CommitText();
                }
            };
            tb.LostFocus += delegate { CommitText(); };

            _textInput = tb;
            Controls.Add(tb);
            tb.BringToFront();
            tb.Focus();
            StartCaretTimer();
            Invalidate();
        }

        private void StartCaretTimer()
        {
            if (_caretTimer == null)
            {
                _caretTimer = new Timer();
                _caretTimer.Interval = 520;
                _caretTimer.Tick += delegate
                {
                    _caretOn = !_caretOn;
                    Invalidate();
                };
            }
            _caretOn = true;
            _caretTimer.Start();
        }

        private void StopCaretTimer()
        {
            if (_caretTimer != null) _caretTimer.Stop();
            _caretOn = true;
        }

        private void CommitText()
        {
            if (_textInput == null) return;
            string text = _textInput.Text;
            TextBox tb = _textInput;
            _textInput = null;
            StopCaretTimer();
            Controls.Remove(tb);
            tb.Dispose();

            if (string.IsNullOrEmpty(text) || _work == null) return;

            Point textPos = _textPos;
            AnnotLayer previousSelected = _selectedLayer;
            PushWorkUndo();
            using (Font font = CreateTextFont())
            using (Graphics g = Graphics.FromImage(_work))
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

                if (_textFill)
                {
                    SizeF sz = g.MeasureString(text, font);
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(225, _ink)))
                        g.FillRectangle(bg, _textPos.X - 4, _textPos.Y - 2, sz.Width + 8, sz.Height + 4);

                    double lum = (_ink.R * 0.299 + _ink.G * 0.587 + _ink.B * 0.114) / 255.0;
                    using (SolidBrush fg = new SolidBrush(lum > 0.55 ? Color.Black : Color.White))
                        g.DrawString(text, font, fg, _textPos.X, _textPos.Y);
                }
                else
                {
                    // 不加投影；可选反差描边，保持文字在复杂背景上可读。
                    using (SolidBrush brush = new SolidBrush(_ink))
                    {
                        if (_textOutline)
                            DrawOutlinedText(g, text, font, brush, _textPos.X, _textPos.Y);
                        else
                            g.DrawString(text, font, brush, _textPos.X, _textPos.Y);
                    }
                }
            }
            EndAnnotationAction();

            // AddLayerFromDiff 只保留了像素差，文字要额外保存一份可编辑的源数据。
            AnnotLayer layer = _selectedLayer;
            if (layer != null && layer != previousSelected && layer.Tool == EditorTool.Text)
            {
                layer.TextContent = text;
                layer.TextFontFamily = _fontFamily;
                layer.TextFontSize = _fontSize;
                layer.TextBold = _textBold;
                layer.TextItalic = _textItalic;
                layer.TextFill = _textFill;
                layer.TextOutline = _textOutline;
                layer.TextOffsetX = textPos.X - layer.Bounds.X;
                layer.TextOffsetY = textPos.Y - layer.Bounds.Y;
            }
            Invalidate();
        }

        private Bitmap RenderTextBitmap(string text, string family, float size,
            bool bold, bool italic, bool fill, bool outline, Color ink,
            out int offsetX, out int offsetY)
        {
            using (Font font = CreateFont(family, size, bold, italic))
            {
                SizeF measured;
                using (Bitmap probe = new Bitmap(1, 1))
                using (Graphics pg = Graphics.FromImage(probe))
                {
                    pg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    measured = pg.MeasureString(text ?? "", font);
                }

                offsetX = fill ? 4 : 2;
                offsetY = fill ? 2 : 2;
                int w = Math.Max(1, (int)Math.Ceiling(measured.Width) + offsetX * 2);
                int h = Math.Max(1, (int)Math.Ceiling(measured.Height) + offsetY * 2);
                Bitmap content = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(content))
                {
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    if (fill)
                    {
                        using (SolidBrush bg = new SolidBrush(Color.FromArgb(225, ink)))
                            g.FillRectangle(bg, offsetX, offsetY, measured.Width, measured.Height);
                        double lum = (ink.R * 0.299 + ink.G * 0.587 + ink.B * 0.114) / 255.0;
                        using (SolidBrush fg = new SolidBrush(lum > 0.55 ? Color.Black : Color.White))
                            g.DrawString(text ?? "", font, fg, offsetX, offsetY);
                    }
                    else
                    {
                        using (SolidBrush brush = new SolidBrush(ink))
                        {
                            if (outline)
                                DrawOutlinedText(g, text ?? "", font, brush,
                                    offsetX, offsetY, ink, size);
                            else
                                g.DrawString(text ?? "", font, brush, offsetX, offsetY);
                        }
                    }
                }
                return content;
            }
        }

        private void RenderTextLayer(AnnotLayer layer, string text, string family, float size,
            bool bold, bool italic, bool fill, bool outline, Color ink)
        {
            if (layer == null) return;

            int oldW = layer.Content != null && layer.Content.Width > 0
                ? layer.Content.Width : Math.Max(1, layer.Bounds.Width);
            int oldH = layer.Content != null && layer.Content.Height > 0
                ? layer.Content.Height : Math.Max(1, layer.Bounds.Height);
            float scaleX = layer.Bounds.Width / (float)oldW;
            float scaleY = layer.Bounds.Height / (float)oldH;
            int anchorX = layer.Bounds.X + (int)Math.Round(layer.TextOffsetX * scaleX);
            int anchorY = layer.Bounds.Y + (int)Math.Round(layer.TextOffsetY * scaleY);

            int offsetX;
            int offsetY;
            Bitmap content = RenderTextBitmap(text, family, size, bold, italic, fill, outline,
                ink, out offsetX, out offsetY);
            Bitmap old = layer.Content;
            layer.Content = content;
            layer.Bounds = new Rectangle(anchorX - offsetX, anchorY - offsetY,
                content.Width, content.Height);
            layer.TextContent = text;
            layer.TextFontFamily = family;
            layer.TextFontSize = size;
            layer.TextBold = bold;
            layer.TextItalic = italic;
            layer.TextFill = fill;
            layer.TextOutline = outline;
            layer.TextOffsetX = offsetX;
            layer.TextOffsetY = offsetY;
            layer.InkColor = ink;
            if (fill)
            {
                double lum = (ink.R * 0.299 + ink.G * 0.587 + ink.B * 0.114) / 255.0;
                layer.ForegroundColor = lum > 0.55 ? Color.Black : Color.White;
            }
            else
            {
                layer.ForegroundColor = Color.Empty;
            }
            if (old != null && !ReferenceEquals(old, content)) old.Dispose();

            RebuildWorkFromLayers();
            RefreshLayerPanel();
            Invalidate();
        }

        private void LoadTextStyleFromLayer(AnnotLayer layer)
        {
            if (layer == null) return;
            if (!string.IsNullOrEmpty(layer.TextFontFamily)) _fontFamily = layer.TextFontFamily;
            if (layer.TextFontSize >= 8f) _fontSize = layer.TextFontSize;
            _textBold = layer.TextBold;
            _textItalic = layer.TextItalic;
            _textFill = layer.TextFill;
            _textOutline = layer.TextOutline;
            if (!layer.InkColor.IsEmpty) _ink = layer.InkColor;
        }

        private void ApplyTextOptionsToSelected()
        {
            if (_tool != EditorTool.Mouse) return;
            if (_selectedLayer == null || _selectedLayer.Tool != EditorTool.Text) return;
            if (string.IsNullOrEmpty(_selectedLayer.TextContent)) return;
            PushLayerUndo();
            RenderTextLayer(_selectedLayer, _selectedLayer.TextContent, _fontFamily, _fontSize,
                _textBold, _textItalic, _textFill, _textOutline, _ink);
        }

        private void ShowOptionsForSelectedLayer()
        {
            if (_optionsBar == null) return;
            if (_selectedLayer != null && _selectedLayer.Tool == EditorTool.Text)
            {
                LoadTextStyleFromLayer(_selectedLayer);
                _optionsBar.Kind = EditorOptionsKind.Text;
                UpdateOptionsBarState();
                _optionsBar.Visible = true;
                _optionsBar.BringToFront();
                PositionToolbar();
                Invalidate();
                return;
            }
            _optionsBar.Visible = false;
            PositionToolbar();
            Invalidate();
        }

        private void EditTextLayer(AnnotLayer layer)
        {
            if (layer == null || layer.Tool != EditorTool.Text) return;
            string content = layer.TextContent ?? "";
            string family = string.IsNullOrEmpty(layer.TextFontFamily)
                ? _fontFamily : layer.TextFontFamily;
            float size = layer.TextFontSize >= 8f ? layer.TextFontSize : _fontSize;
            Color ink = layer.InkColor.IsEmpty ? _ink : layer.InkColor;
            using (TextLayerDialog dialog = new TextLayerDialog(content, family, size,
                layer.TextBold, layer.TextItalic, layer.TextFill, layer.TextOutline, ink))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                PushLayerUndo();
                _ink = dialog.InkValue;
                _fontFamily = dialog.FontFamilyName;
                _fontSize = dialog.FontSizeValue;
                _textBold = dialog.BoldValue;
                _textItalic = dialog.ItalicValue;
                _textFill = dialog.FillValue;
                _textOutline = dialog.OutlineValue;
                RenderTextLayer(layer, dialog.TextValue, _fontFamily, _fontSize,
                    _textBold, _textItalic, _textFill, _textOutline, _ink);
                _selectedGroup = null;
                _selectedLayer = layer;
                _activeGroup = layer.Group;
                RefreshLayerPanel();
                ShowOptionsForSelectedLayer();
            }
        }

        private void RemoveTextInput(bool commit)
        {
            if (_textInput == null) return;
            if (commit) { CommitText(); return; }
            TextBox tb = _textInput;
            _textInput = null;
            StopCaretTimer();
            Controls.Remove(tb);
            tb.Dispose();
            Invalidate();
        }

        private void PushWorkUndo()
        {
            if (_work == null) return;
            PushUndoCore(true);
        }

        private void PushLayerUndo()
        {
            if (_work == null) return;
            PushUndoCore(false);
        }

        private void PushUndoCore(bool beginAction)
        {
            if (_work == null) return;

            _editUndo.Add((Bitmap)_work.Clone());
            _editUndoLayers.Add(SnapshotLayers());
            if (_editUndo.Count > 12)
            {
                _editUndo[0].Dispose();
                _editUndo.RemoveAt(0);
                _editUndoLayers.RemoveAt(0);
            }
            foreach (Bitmap b in _editRedo) b.Dispose();
            _editRedo.Clear();
            _editRedoLayers.Clear();

            if (beginAction && _actionBefore == null)
            {
                _actionBefore = (Bitmap)_work.Clone();
                _actionTool = _tool;
            }
        }

        private List<GroupSnapshot> SnapshotLayers()
        {
            List<GroupSnapshot> list = new List<GroupSnapshot>();
            foreach (LayerGroup group in _groups)
            {
                GroupSnapshot gs = new GroupSnapshot();
                gs.Name = group.Name;
                gs.Visible = group.Visible;
                gs.Expanded = group.Expanded;
                gs.Locked = group.Locked;
                gs.Layers = new List<LayerSnapshot>();
                foreach (AnnotLayer layer in group.Layers)
                {
                    LayerSnapshot s = new LayerSnapshot();
                    s.Name = layer.Name;
                    s.Content = layer.Content;
                    s.Bounds = layer.Bounds;
                    s.Visible = layer.Visible;
                    s.Locked = layer.Locked;
                    s.Angle = layer.Angle;
                    s.Tool = layer.Tool;
                    s.InkColor = layer.InkColor;
                    s.ForegroundColor = layer.ForegroundColor;
                    s.TextContent = layer.TextContent;
                    s.TextFontFamily = layer.TextFontFamily;
                    s.TextFontSize = layer.TextFontSize;
                    s.TextBold = layer.TextBold;
                    s.TextItalic = layer.TextItalic;
                    s.TextFill = layer.TextFill;
                    s.TextOutline = layer.TextOutline;
                    s.TextOffsetX = layer.TextOffsetX;
                    s.TextOffsetY = layer.TextOffsetY;
                    gs.Layers.Add(s);
                }
                list.Add(gs);
            }
            return list;
        }

        private void RestoreLayers(List<GroupSnapshot> snapshot)
        {
            _groups.Clear();
            _layers.Clear();
            _selectedLayer = null;
            _selectedGroup = null;
            _activeGroup = null;
            _layerDragging = false;
            _layerResizing = false;
            _layerRotating = false;
            if (snapshot != null)
            {
                foreach (GroupSnapshot gs in snapshot)
                {
                    LayerGroup group = new LayerGroup();
                    group.Name = gs.Name;
                    group.Visible = gs.Visible;
                    group.Expanded = gs.Expanded;
                    group.Locked = gs.Locked;
                    if (gs.Layers != null)
                    {
                        foreach (LayerSnapshot s in gs.Layers)
                        {
                            AnnotLayer layer = new AnnotLayer();
                            layer.Name = s.Name;
                            layer.Content = s.Content;
                            layer.Bounds = s.Bounds;
                            layer.Visible = s.Visible;
                            layer.Locked = s.Locked;
                            layer.Angle = s.Angle;
                            layer.Tool = s.Tool;
                            layer.InkColor = s.InkColor;
                            layer.ForegroundColor = s.ForegroundColor;
                            layer.TextContent = s.TextContent;
                            layer.TextFontFamily = s.TextFontFamily;
                            layer.TextFontSize = s.TextFontSize;
                            layer.TextBold = s.TextBold;
                            layer.TextItalic = s.TextItalic;
                            layer.TextFill = s.TextFill;
                            layer.TextOutline = s.TextOutline;
                            layer.TextOffsetX = s.TextOffsetX;
                            layer.TextOffsetY = s.TextOffsetY;
                            layer.Group = group;
                            group.Layers.Add(layer);
                        }
                    }
                    _groups.Add(group);
                }
            }
            if (_groups.Count > 0) _activeGroup = _groups[_groups.Count - 1];
            _groupSeq = Math.Max(_groupSeq, _groups.Count);
            SyncFlatLayers();
            RefreshLayerPanel();
        }

        // ───────── 图层 / 标注对象 ─────────

        private string NextLayerName(EditorTool tool)
        {
            string baseName = ToolName(tool);
            if (tool == EditorTool.Highlight) baseName = "记号笔";
            if (tool == EditorTool.Mouse) baseName = "标注";
            return baseName + " " + (++_layerSeq);
        }

        private string NextGroupName()
        {
            return "图层组 " + (++_groupSeq);
        }

        private LayerGroup CreateGroup(string name)
        {
            LayerGroup group = new LayerGroup();
            group.Name = name;
            group.Visible = true;
            group.Expanded = true;
            _groups.Add(group);
            _activeGroup = group;
            return group;
        }

        private LayerGroup EnsureActiveGroup()
        {
            if (_activeGroup == null || !_groups.Contains(_activeGroup))
            {
                _activeGroup = _groups.Count == 0
                    ? CreateGroup(NextGroupName())
                    : _groups[_groups.Count - 1];
            }
            if (!_activeGroup.Visible) _activeGroup.Visible = true;
            return _activeGroup;
        }

        private void SyncFlatLayers()
        {
            _layers.Clear();
            foreach (LayerGroup group in _groups)
            {
                if (group == null) continue;
                foreach (AnnotLayer layer in group.Layers)
                {
                    if (layer != null) _layers.Add(layer);
                }
            }
        }

        private bool IsLayerVisible(AnnotLayer layer)
        {
            if (layer == null || !layer.Visible) return false;
            return layer.Group == null || layer.Group.Visible;
        }

        private static bool ToolUsesInk(EditorTool tool)
        {
            switch (tool)
            {
                case EditorTool.Rect:
                case EditorTool.Ellipse:
                case EditorTool.RoundRect:
                case EditorTool.Line:
                case EditorTool.Number:
                case EditorTool.Arrow:
                case EditorTool.DoubleArrow:
                case EditorTool.ReverseArrow:
                case EditorTool.CurvedArrow:
                case EditorTool.Pen:
                case EditorTool.Highlight:
                case EditorTool.Text:
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsLayerLocked(AnnotLayer layer)
        {
            if (layer == null) return false;
            return layer.Locked || (layer.Group != null && layer.Group.Locked);
        }

        private void ClearLayers()
        {
            foreach (LayerGroup group in _groups)
            {
                foreach (AnnotLayer layer in group.Layers)
                {
                    if (layer.Content != null) layer.Content.Dispose();
                }
            }
            _groups.Clear();
            _layers.Clear();
            _selectedLayer = null;
            _selectedGroup = null;
            _activeGroup = null;
            _layerRowTargets.Clear();
            _layerSeq = 0;
            _groupSeq = 0;
            _layerDragging = false;
            _layerResizing = false;
            _layerRotating = false;
        }

        private void EndAnnotationAction()
        {
            if (_actionBefore == null) return;
            Bitmap before = _actionBefore;
            EditorTool tool = _actionTool;
            _actionBefore = null;
            _actionTool = EditorTool.Mouse;

            if (_work != null && before.Width == _work.Width && before.Height == _work.Height &&
                tool != EditorTool.Eraser)
            {
                AddLayerFromDiff(before, tool);
            }
            before.Dispose();
            RefreshLayerPanel();
        }

        private void MaybeEndAnnotationAction()
        {
            if (_actionBefore == null) return;
            if (_drawingEdit || _arrowGesture || _arrowPending || _curveAdjusting ||
                _markerLineActive || _penLineActive || _shiftLineActive ||
                _textInput != null)
                return;
            EndAnnotationAction();
        }

        /// <summary>选框擦除：把框内的标注抹掉，并生成一个可移动、可缩放的橡皮图层。</summary>
        private void CommitEraserBox(Point a, Point b)
        {
            if (_work == null)
            {
                EndAnnotationAction();
                return;
            }

            Rectangle rect = new Rectangle(
                Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
                Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
            rect = Rectangle.Intersect(rect, new Rectangle(0, 0, _work.Width, _work.Height));

            if (rect.Width < 2 || rect.Height < 2)
            {
                EndAnnotationAction();
                return;
            }

            Bitmap source = _base != null && _base.Width == _work.Width && _base.Height == _work.Height
                ? _base
                : _work;
            Bitmap content = source.Clone(rect, PixelFormat.Format32bppArgb);

            AnnotLayer layer = new AnnotLayer();
            layer.Name = NextLayerName(EditorTool.Eraser);
            layer.Content = content;
            layer.Bounds = rect;
            layer.Angle = 0f;
            layer.Tool = EditorTool.Eraser;
            layer.InkColor = _ink;

            LayerGroup group = EnsureActiveGroup();
            layer.Group = group;
            group.Layers.Add(layer);
            SyncFlatLayers();
            _selectedGroup = null;
            _selectedLayer = layer;

            RebuildWorkFromLayers();
            RefreshLayerPanel();
            EndAnnotationAction();

            // 擦完立即回到光标模式，方便直接拖动/缩放刚生成的橡皮图层。
            EnterCursorMode();
        }

        private void AddLayerFromDiff(Bitmap before, EditorTool tool)
        {
            if (before == null || _work == null) return;

            int w = _work.Width;
            int h = _work.Height;
            Rectangle area = new Rectangle(0, 0, w, h);
            BitmapData oldData = null;
            BitmapData newData = null;
            try
            {
                oldData = before.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                newData = _work.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                int oldStride = oldData.Stride;
                int newStride = newData.Stride;
                if (oldStride != newStride) return;

                byte[] oldBytes = new byte[oldStride * h];
                byte[] newBytes = new byte[newStride * h];
                Marshal.Copy(oldData.Scan0, oldBytes, 0, oldBytes.Length);
                Marshal.Copy(newData.Scan0, newBytes, 0, newBytes.Length);

                int minX = w, minY = h, maxX = -1, maxY = -1;
                for (int y = 0; y < h; y++)
                {
                    int row = y * newStride;
                    for (int x = 0; x < w; x++)
                    {
                        int i = row + x * 4;
                        if (oldBytes[i] == newBytes[i] &&
                            oldBytes[i + 1] == newBytes[i + 1] &&
                            oldBytes[i + 2] == newBytes[i + 2] &&
                            oldBytes[i + 3] == newBytes[i + 3])
                            continue;
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
                if (maxX < minX || maxY < minY) return;

                Rectangle bounds = new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
                Bitmap content = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
                BitmapData contentData = null;
                try
                {
                    contentData = content.LockBits(
                        new Rectangle(0, 0, content.Width, content.Height),
                        ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                    int stride = contentData.Stride;
                    byte[] contentBytes = new byte[stride * content.Height];

                    bool highlight = tool == EditorTool.Highlight;
                    bool mosaic = tool == EditorTool.Mosaic;
                    byte inkB = (byte)_ink.B;
                    byte inkG = (byte)_ink.G;
                    byte inkR = (byte)_ink.R;

                    for (int y = 0; y < bounds.Height; y++)
                    {
                        int srcRow = (y + bounds.Y) * newStride;
                        int dstRow = y * stride;
                        for (int x = 0; x < bounds.Width; x++)
                        {
                            int sx = x + bounds.X;
                            int si = srcRow + sx * 4;
                            int di = dstRow + x * 4;
                            if (!mosaic &&
                                oldBytes[si] == newBytes[si] &&
                                oldBytes[si + 1] == newBytes[si + 1] &&
                                oldBytes[si + 2] == newBytes[si + 2] &&
                                oldBytes[si + 3] == newBytes[si + 3])
                                continue;

                            if (highlight)
                            {
                                contentBytes[di] = inkB;
                                contentBytes[di + 1] = inkG;
                                contentBytes[di + 2] = inkR;
                                contentBytes[di + 3] = 80;
                            }
                            else
                            {
                                contentBytes[di] = newBytes[si];
                                contentBytes[di + 1] = newBytes[si + 1];
                                contentBytes[di + 2] = newBytes[si + 2];
                                contentBytes[di + 3] = 255;
                            }
                        }
                    }
                    Marshal.Copy(contentBytes, 0, contentData.Scan0, contentBytes.Length);
                }
                finally
                {
                    if (contentData != null) content.UnlockBits(contentData);
                }

                AnnotLayer layer = new AnnotLayer();
                layer.Name = NextLayerName(tool);
                layer.Content = content;
                layer.Bounds = bounds;
                layer.Angle = 0f;
                layer.Tool = tool;
                layer.InkColor = _ink;
                if (tool == EditorTool.Number)
                    layer.ForegroundColor = Color.White;
                else if (tool == EditorTool.Text && _textFill)
                    layer.ForegroundColor = Luminance(_ink) > 0.55 ? Color.Black : Color.White;
                LayerGroup group = EnsureActiveGroup();
                layer.Group = group;
                group.Layers.Add(layer);
                SyncFlatLayers();
                _selectedGroup = null;
                _selectedLayer = layer;
            }
            finally
            {
                if (oldData != null) before.UnlockBits(oldData);
                if (newData != null) _work.UnlockBits(newData);
            }
        }

        private void RebuildWorkFromLayers()
        {
            if (_base == null) return;
            Bitmap next = (Bitmap)_base.Clone();
            using (Graphics g = Graphics.FromImage(next))
            {
                g.CompositingMode = CompositingMode.SourceOver;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                foreach (AnnotLayer layer in _layers)
                {
                    if (!IsLayerVisible(layer) || layer.Content == null) continue;
                    DrawLayerContent(g, layer);
                }
            }
            Bitmap old = _work;
            _work = next;
            if (old != null) old.Dispose();
        }

        private void DrawLayerContent(Graphics g, AnnotLayer layer)
        {
            if (layer == null || layer.Content == null) return;
            Rectangle bounds = layer.Bounds;
            GraphicsState state = g.Save();
            if (Math.Abs(layer.Angle) > 0.01f)
            {
                PointF center = new PointF(bounds.X + bounds.Width / 2f,
                    bounds.Y + bounds.Height / 2f);
                g.TranslateTransform(center.X, center.Y);
                g.RotateTransform(layer.Angle);
                g.TranslateTransform(-center.X, -center.Y);
            }

            if (layer.Tool == EditorTool.Eraser && _base != null &&
                _base.Width == _work.Width && _base.Height == _work.Height)
            {
                // 橡皮图层不保存画面，只按当前位置从原图取样，这样移动/缩放后仍精确露出底图。
                Rectangle src = Rectangle.Intersect(
                    new Rectangle(0, 0, _base.Width, _base.Height), bounds);
                if (src.Width > 0 && src.Height > 0)
                {
                    Rectangle dst = new Rectangle(
                        bounds.X + (src.X - bounds.X), bounds.Y + (src.Y - bounds.Y),
                        src.Width, src.Height);
                    g.DrawImage(_base, dst, src, GraphicsUnit.Pixel);
                }
            }
            else
            {
                g.DrawImage(layer.Content, bounds);
            }
            g.Restore(state);
        }

        private void BuildLayerPanel()
        {
            if (_layerPanel != null) return;

            LayerPanel panel = new LayerPanel();
            panel.RowSelected += delegate(int row)
            {
                LayerRowTarget target = RowTarget(row);
                if (target == null) return;
                _tool = EditorTool.Mouse;
                _cursorActive = true;
                Cursor = Cursors.Default;
                if (target.IsGroup)
                {
                    _selectedGroup = target.Group;
                    _selectedLayer = null;
                    _activeGroup = target.Group;
                }
                else
                {
                    _selectedGroup = null;
                    _selectedLayer = target.Layer;
                    _activeGroup = target.Layer.Group;
                }
                UpdateToolButtons();
                ShowOptionsForSelectedLayer();
                RefreshLayerPanel();
                Invalidate();
            };
            panel.VisibilityToggled += delegate(int row)
            {
                LayerRowTarget target = RowTarget(row);
                if (target == null) return;
                EndMarkerInteraction();
                PushLayerUndo();
                if (target.IsGroup)
                {
                    target.Group.Visible = !target.Group.Visible;
                    if (!target.Group.Visible && _selectedLayer != null &&
                        _selectedLayer.Group == target.Group)
                    {
                        _selectedLayer = null;
                        _selectedGroup = target.Group;
                    }
                }
                else if (target.Layer != null)
                {
                    target.Layer.Visible = !target.Layer.Visible;
                }
                RebuildWorkFromLayers();
                RefreshLayerPanel();
                PositionLayerPanel();
                Invalidate();
            };
            panel.ExpandToggled += delegate(int row)
            {
                LayerRowTarget target = RowTarget(row);
                if (target == null || !target.IsGroup) return;
                target.Group.Expanded = !target.Group.Expanded;
                RefreshLayerPanel();
                Invalidate();
            };
            panel.LockToggled += delegate(int row)
            {
                LayerRowTarget target = RowTarget(row);
                if (target == null) return;
                EndMarkerInteraction();
                PushLayerUndo();
                if (target.IsGroup)
                {
                    target.Group.Locked = !target.Group.Locked;
                }
                else if (target.Layer != null)
                {
                    target.Layer.Locked = !target.Layer.Locked;
                }
                RefreshLayerPanel();
                Invalidate();
            };
            panel.AddGroupClicked += delegate { AddLayerGroup(); };
            panel.DuplicateClicked += delegate { DuplicateSelectedItem(); };
            panel.DeleteClicked += delegate(int row)
            {
                LayerRowTarget target = RowTarget(row);
                if (target == null) return;
                if (target.IsGroup) DeleteGroup(target.Group);
                else if (target.Layer != null) DeleteLayer(target.Layer);
            };
            panel.MoveRequested += delegate(int row, int delta)
            {
                LayerRowTarget target = RowTarget(row);
                if (target == null) return;
                if (target.IsGroup) MoveGroupOrder(target.Group, delta);
                else if (target.Layer != null) MoveLayerOrder(target.Layer, delta);
            };
            panel.RowMoveRequested += delegate(int fromRow, int toRow, bool after)
            {
                MoveRow(fromRow, toRow, after);
            };
            panel.RenameRequested += delegate(int row)
            {
                LayerRowTarget target = RowTarget(row);
                if (target == null) return;
                if (target.IsGroup) RenameGroup(target.Group);
                else if (target.Layer != null) RenameLayer(target.Layer);
            };
            panel.EditRequested += delegate(int row)
            {
                LayerRowTarget target = RowTarget(row);
                if (target == null) return;
                if (!target.IsGroup && target.Layer != null &&
                    target.Layer.Tool == EditorTool.Text)
                {
                    EditTextLayer(target.Layer);
                    return;
                }
                if (target.IsGroup) RenameGroup(target.Group);
                else if (target.Layer != null) RenameLayer(target.Layer);
            };
            panel.CloseClicked += delegate { HideLayerPanel(); };

            _layerPanel = panel;
            panel.Visible = false;
            Controls.Add(panel);
            panel.BringToFront();

            LayerPanelToggleButton toggle = new LayerPanelToggleButton();
            toggle.Visible = false;
            toggle.Click += delegate { ShowLayerPanel(); };
            _layerPanelButton = toggle;
            Controls.Add(toggle);
        }

        private LayerRowTarget RowTarget(int row)
        {
            if (row < 0 || row >= _layerRowTargets.Count) return null;
            return _layerRowTargets[row];
        }

        private void RefreshLayerPanel()
        {
            _cursor = new Point(-1, -1);
            if (_layerPanel == null) return;
            List<LayerRowData> rows = new List<LayerRowData>();
            _layerRowTargets.Clear();

            for (int gi = _groups.Count - 1; gi >= 0; gi--)
            {
                LayerGroup group = _groups[gi];
                LayerRowData groupRow = new LayerRowData();
                groupRow.Name = group.Name;
                groupRow.Visible = group.Visible;
                groupRow.IsGroup = true;
                groupRow.Expanded = group.Expanded;
                groupRow.HasChildren = group.Layers.Count > 0;
                groupRow.IsActiveGroup = group == _activeGroup;
                groupRow.ChildCount = group.Layers.Count;
                groupRow.Locked = group.Locked;
                groupRow.Group = group;
                rows.Add(groupRow);
                LayerRowTarget groupTarget = new LayerRowTarget();
                groupTarget.Group = group;
                groupTarget.IsGroup = true;
                _layerRowTargets.Add(groupTarget);

                if (!group.Visible || !group.Expanded) continue;
                for (int li = group.Layers.Count - 1; li >= 0; li--)
                {
                    AnnotLayer layer = group.Layers[li];
                    LayerRowData layerRow = new LayerRowData();
                    layerRow.Name = layer.Name;
                    layerRow.Visible = layer.Visible;
                    layerRow.IsGroup = false;
                    layerRow.Locked = layer.Locked;
                    layerRow.ParentLocked = group.Locked;
                    layerRow.Group = group;
                    layerRow.Layer = layer;
                    rows.Add(layerRow);
                    LayerRowTarget layerTarget = new LayerRowTarget();
                    layerTarget.Group = group;
                    layerTarget.Layer = layer;
                    layerTarget.IsGroup = false;
                    _layerRowTargets.Add(layerTarget);
                }
            }

            int selected = -1;
            for (int i = 0; i < _layerRowTargets.Count; i++)
            {
                LayerRowTarget target = _layerRowTargets[i];
                if (target.IsGroup && target.Group == _selectedGroup) { selected = i; break; }
                if (!target.IsGroup && target.Layer == _selectedLayer) { selected = i; break; }
            }
            _layerPanel.SetRows(rows, selected);
            PositionLayerPanel();
        }

        private void PositionLayerPanel()
        {
            if (_layerPanel == null) return;
            int w = _layerPanel.Width;
            int h = _layerPanel.Height;

            // 优先选区右侧；放不下放左侧；左右都放不下（选区贴屏幕左缘且很宽）
            // 就放到选区底部下方，底部不够再放上方，避免面板直接盖住选区左下角。
            int x = _sel.Right + 8;
            int y = _sel.Top;
            if (x + w > ClientSize.Width - 8)
            {
                x = _sel.Left - w - 8;
                if (x < 8)
                {
                    x = _sel.Right - w;
                    if (x < 8) x = 8;
                    y = _sel.Bottom + 7;
                    if (y + h > ClientSize.Height - 8)
                    {
                        y = _sel.Top - h - 7;
                        if (y < 8) y = 8;
                    }
                }
            }
            if (y + h > ClientSize.Height - 8) y = ClientSize.Height - h - 8;
            if (y < 8) y = 8;
            _layerPanel.Location = new Point(x, y);

            if (_layerPanelButton != null && _layerPanelButton.Visible)
            {
                int bw = _layerPanelButton.Width;
                int bh = _layerPanelButton.Height;
                int bx;
                if (_sel.Right + 4 + bw <= ClientSize.Width - 4)
                    bx = _sel.Right + 4;
                else if (_sel.Left - 4 - bw >= 4)
                    bx = _sel.Left - 4 - bw;
                else
                    bx = Math.Max(4, _sel.Right - bw - 4);

                int by = _sel.Top;
                if (by + bh > ClientSize.Height - 4) by = ClientSize.Height - bh - 4;
                if (by < 4) by = 4;
                _layerPanelButton.Location = new Point(bx, by);
            }
        }

        private void HideLayerPanel()
        {
            if (_layerPanel == null) return;
            _layerPanel.Visible = false;
            if (_layerPanelButton != null)
            {
                _layerPanelButton.Visible = true;
                PositionLayerPanel();
                _layerPanelButton.BringToFront();
            }
            Invalidate();
        }

        private void ShowLayerPanel()
        {
            if (!_editing || _layerPanel == null) return;
            _layerPanel.Visible = true;
            if (_layerPanelButton != null) _layerPanelButton.Visible = false;
            RefreshLayerPanel();
            PositionLayerPanel();
            _layerPanel.BringToFront();
            Invalidate();
        }

        private void DuplicateSelectedItem()
        {
            if (_selectedGroup != null)
            {
                DuplicateGroup(_selectedGroup);
                return;
            }
            if (_selectedLayer == null || _selectedLayer.Content == null ||
                IsLayerLocked(_selectedLayer)) return;
            EndMarkerInteraction();
            PushLayerUndo();
            AnnotLayer copy = new AnnotLayer();
            copy.Name = _selectedLayer.Name + " 副本";
            copy.Content = (Bitmap)_selectedLayer.Content.Clone();
            copy.Bounds = new Rectangle(_selectedLayer.Bounds.X + 12,
                _selectedLayer.Bounds.Y + 12,
                _selectedLayer.Bounds.Width, _selectedLayer.Bounds.Height);
            copy.Visible = _selectedLayer.Visible;
            copy.Locked = _selectedLayer.Locked;
            copy.Angle = _selectedLayer.Angle;
            copy.Tool = _selectedLayer.Tool;
            copy.InkColor = _selectedLayer.InkColor;
            copy.ForegroundColor = _selectedLayer.ForegroundColor;
            CopyTextMetadata(_selectedLayer, copy);
            LayerGroup group = _selectedLayer.Group ?? EnsureActiveGroup();
            copy.Group = group;
            int index = group.Layers.IndexOf(_selectedLayer);
            group.Layers.Insert(index >= 0 ? index + 1 : group.Layers.Count, copy);
            SyncFlatLayers();
            _selectedGroup = null;
            _selectedLayer = copy;
            _activeGroup = group;
            RebuildWorkFromLayers();
            RefreshLayerPanel();
            Invalidate();
        }

        private void DuplicateGroup(LayerGroup group)
        {
            if (group == null || group.Locked) return;
            EndMarkerInteraction();
            PushLayerUndo();
            LayerGroup copy = new LayerGroup();
            copy.Name = group.Name + " 副本";
            copy.Visible = group.Visible;
            copy.Expanded = group.Expanded;
            copy.Locked = group.Locked;
            foreach (AnnotLayer layer in group.Layers)
            {
                if (layer.Content == null) continue;
                AnnotLayer child = new AnnotLayer();
                child.Name = layer.Name + " 副本";
                child.Content = (Bitmap)layer.Content.Clone();
                child.Bounds = new Rectangle(layer.Bounds.X + 12, layer.Bounds.Y + 12,
                    layer.Bounds.Width, layer.Bounds.Height);
                child.Visible = layer.Visible;
                child.Locked = layer.Locked;
                child.Angle = layer.Angle;
                child.Tool = layer.Tool;
                child.InkColor = layer.InkColor;
                child.ForegroundColor = layer.ForegroundColor;
                CopyTextMetadata(layer, child);
                child.Group = copy;
                copy.Layers.Add(child);
            }
            int index = _groups.IndexOf(group);
            _groups.Insert(index + 1, copy);
            _activeGroup = copy;
            _selectedGroup = copy;
            _selectedLayer = null;
            SyncFlatLayers();
            RebuildWorkFromLayers();
            RefreshLayerPanel();
            Invalidate();
        }

        private void AddLayerGroup()
        {
            EndMarkerInteraction();
            PushLayerUndo();
            LayerGroup group = CreateGroup(NextGroupName());
            _selectedGroup = group;
            _selectedLayer = null;
            _activeGroup = group;
            SyncFlatLayers();
            RefreshLayerPanel();
            Invalidate();
        }

        private void NudgeSelectedLayer(int dx, int dy)
        {
            if (_selectedLayer == null || (dx == 0 && dy == 0)) return;
            if (IsLayerLocked(_selectedLayer)) return;
            EndMarkerInteraction();
            PushLayerUndo();
            _selectedLayer.Bounds = new Rectangle(
                _selectedLayer.Bounds.X + dx,
                _selectedLayer.Bounds.Y + dy,
                _selectedLayer.Bounds.Width,
                _selectedLayer.Bounds.Height);
            RebuildWorkFromLayers();
            RefreshLayerPanel();
            Invalidate();
        }

        private void NudgeSelectedGroup(int dx, int dy)
        {
            if (_selectedGroup == null || (dx == 0 && dy == 0)) return;
            if (_selectedGroup.Locked) return;
            EndMarkerInteraction();
            PushLayerUndo();
            foreach (AnnotLayer layer in _selectedGroup.Layers)
            {
                layer.Bounds = new Rectangle(layer.Bounds.X + dx, layer.Bounds.Y + dy,
                    layer.Bounds.Width, layer.Bounds.Height);
            }
            RebuildWorkFromLayers();
            RefreshLayerPanel();
            Invalidate();
        }

        private void DeleteLayer(AnnotLayer layer)
        {
            if (layer == null || layer.Group == null || IsLayerLocked(layer)) return;
            int index = layer.Group.Layers.IndexOf(layer);
            if (index < 0) return;
            EndMarkerInteraction();
            PushLayerUndo();
            layer.Group.Layers.RemoveAt(index);
            if (_selectedLayer == layer) _selectedLayer = null;
            SyncFlatLayers();
            RebuildWorkFromLayers();
            RefreshLayerPanel();
            Invalidate();
        }

        private void DeleteGroup(LayerGroup group)
        {
            if (group == null || group.Locked) return;
            int index = _groups.IndexOf(group);
            if (index < 0) return;
            EndMarkerInteraction();
            PushLayerUndo();
            _groups.RemoveAt(index);
            if (_selectedGroup == group) _selectedGroup = null;
            if (_selectedLayer != null && _selectedLayer.Group == group) _selectedLayer = null;
            if (_activeGroup == group)
                _activeGroup = _groups.Count > 0 ? _groups[_groups.Count - 1] : null;
            SyncFlatLayers();
            RebuildWorkFromLayers();
            RefreshLayerPanel();
            Invalidate();
        }

        private void MoveRow(int fromRow, int toRow, bool after)
        {
            LayerRowTarget source = RowTarget(fromRow);
            LayerRowTarget target = RowTarget(toRow);
            if (source == null || target == null || source == target) return;
            if (source.IsGroup)
            {
                if (!target.IsGroup) return;
                MoveGroupTo(source.Group, target.Group, after);
            }
            else
            {
                if (target.IsGroup)
                {
                    MoveLayerToGroup(source.Layer, target.Group);
                    return;
                }
                MoveLayerTo(source.Layer, target.Layer, after);
            }
        }

        private void MoveGroupTo(LayerGroup group, LayerGroup target, bool after)
        {
            if (group == null || target == null || group == target || group.Locked || target.Locked)
                return;
            int from = _groups.IndexOf(group);
            int to = _groups.IndexOf(target);
            if (from < 0 || to < 0) return;

            EndMarkerInteraction();
            PushLayerUndo();
            _groups.RemoveAt(from);
            if (from < to) to--;
            int insert = after ? to : to + 1;
            insert = Math.Max(0, Math.Min(_groups.Count, insert));
            _groups.Insert(insert, group);
            SyncFlatLayers();
            RebuildWorkFromLayers();
            RefreshLayerPanel();
            Invalidate();
        }

        private void MoveLayerTo(AnnotLayer layer, AnnotLayer target, bool after)
        {
            if (layer == null || target == null || layer == target ||
                layer.Group == null || target.Group == null ||
                IsLayerLocked(layer) || IsLayerLocked(target))
                return;
            if (layer.Group.Locked || target.Group.Locked) return;

            LayerGroup fromGroup = layer.Group;
            LayerGroup toGroup = target.Group;
            int from = fromGroup.Layers.IndexOf(layer);
            int to = toGroup.Layers.IndexOf(target);
            if (from < 0 || to < 0) return;

            EndMarkerInteraction();
            PushLayerUndo();
            fromGroup.Layers.RemoveAt(from);
            if (fromGroup == toGroup && from < to) to--;
            layer.Group = toGroup;
            int insert = after ? to : to + 1;
            insert = Math.Max(0, Math.Min(toGroup.Layers.Count, insert));
            toGroup.Layers.Insert(insert, layer);
            _activeGroup = toGroup;
            SyncFlatLayers();
            RebuildWorkFromLayers();
            RefreshLayerPanel();
            Invalidate();
        }

        private void MoveLayerToGroup(AnnotLayer layer, LayerGroup group)
        {
            if (layer == null || group == null || layer.Group == null ||
                IsLayerLocked(layer) || group.Locked || layer.Group.Locked)
                return;

            LayerGroup fromGroup = layer.Group;
            int from = fromGroup.Layers.IndexOf(layer);
            if (from < 0) return;
            if (fromGroup == group && from == group.Layers.Count - 1)
            {
                group.Expanded = true;
                RefreshLayerPanel();
                return;
            }

            EndMarkerInteraction();
            PushLayerUndo();
            fromGroup.Layers.RemoveAt(from);
            layer.Group = group;
            group.Layers.Add(layer);
            group.Expanded = true;
            _activeGroup = group;
            _selectedGroup = null;
            _selectedLayer = layer;
            SyncFlatLayers();
            RebuildWorkFromLayers();
            RefreshLayerPanel();
            Invalidate();
        }

        private void MoveLayerOrder(AnnotLayer layer, int delta)
        {
            if (layer == null || layer.Group == null || delta == 0 || IsLayerLocked(layer)) return;
            List<AnnotLayer> list = layer.Group.Layers;
            int index = list.IndexOf(layer);
            if (index < 0) return;
            int target = index - delta;
            target = Math.Max(0, Math.Min(list.Count - 1, target));
            if (target == index) return;

            EndMarkerInteraction();
            PushLayerUndo();
            list.RemoveAt(index);
            list.Insert(target, layer);
            SyncFlatLayers();
            RebuildWorkFromLayers();
            RefreshLayerPanel();
            Invalidate();
        }

        private static void CopyTextMetadata(AnnotLayer source, AnnotLayer target)
        {
            if (source == null || target == null) return;
            target.TextContent = source.TextContent;
            target.TextFontFamily = source.TextFontFamily;
            target.TextFontSize = source.TextFontSize;
            target.TextBold = source.TextBold;
            target.TextItalic = source.TextItalic;
            target.TextFill = source.TextFill;
            target.TextOutline = source.TextOutline;
            target.TextOffsetX = source.TextOffsetX;
            target.TextOffsetY = source.TextOffsetY;
        }

        private void MoveGroupOrder(LayerGroup group, int delta)
        {
            if (group == null || delta == 0 || group.Locked) return;
            int index = _groups.IndexOf(group);
            if (index < 0) return;
            int target = index - delta;
            target = Math.Max(0, Math.Min(_groups.Count - 1, target));
            if (target == index) return;

            EndMarkerInteraction();
            PushLayerUndo();
            _groups.RemoveAt(index);
            _groups.Insert(target, group);
            SyncFlatLayers();
            RebuildWorkFromLayers();
            RefreshLayerPanel();
            Invalidate();
        }

        private void RenameLayer(AnnotLayer layer)
        {
            if (layer == null) return;
            using (TextPromptDialog dialog = new TextPromptDialog(
                "重命名控件", "输入新的控件名称：", layer.Name))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string value = dialog.Value;
                if (string.IsNullOrEmpty(value) || value == layer.Name) return;
                PushLayerUndo();
                layer.Name = value;
                RefreshLayerPanel();
            }
        }

        private void RenameGroup(LayerGroup group)
        {
            if (group == null) return;
            using (TextPromptDialog dialog = new TextPromptDialog(
                "重命名图层组", "输入新的图层组名称：", group.Name))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string value = dialog.Value;
                if (string.IsNullOrEmpty(value) || value == group.Name) return;
                PushLayerUndo();
                group.Name = value;
                RefreshLayerPanel();
            }
        }

        private static PointF LayerCenter(AnnotLayer layer)
        {
            Rectangle b = layer.Bounds;
            return new PointF(b.X + b.Width / 2f, b.Y + b.Height / 2f);
        }

        private static PointF RotatePoint(PointF point, PointF center, float degrees)
        {
            if (Math.Abs(degrees) < 0.01f) return point;
            double rad = degrees * Math.PI / 180.0;
            float cos = (float)Math.Cos(rad);
            float sin = (float)Math.Sin(rad);
            float dx = point.X - center.X;
            float dy = point.Y - center.Y;
            return new PointF(center.X + dx * cos - dy * sin,
                center.Y + dx * sin + dy * cos);
        }

        private AnnotLayer HitLayer(Point client)
        {
            if (_sel.IsEmpty) return null;
            PointF rel = new PointF(client.X - _sel.Left, client.Y - _sel.Top);
            for (int i = _layers.Count - 1; i >= 0; i--)
            {
                AnnotLayer layer = _layers[i];
                if (!IsLayerVisible(layer) || IsLayerLocked(layer) || layer.Content == null) continue;
                Rectangle b = layer.Bounds;
                PointF local = RotatePoint(rel, LayerCenter(layer), -layer.Angle);
                if (local.X < b.Left || local.X >= b.Right ||
                    local.Y < b.Top || local.Y >= b.Bottom) continue;

                int lx = (int)Math.Floor(local.X - b.X);
                int ly = (int)Math.Floor(local.Y - b.Y);
                int cw = layer.Content.Width;
                int ch = layer.Content.Height;
                if (cw <= 0 || ch <= 0 || b.Width <= 0 || b.Height <= 0) continue;
                int sx = lx * cw / b.Width;
                int sy = ly * ch / b.Height;
                int r = 2;
                for (int y = Math.Max(0, sy - r); y <= Math.Min(ch - 1, sy + r); y++)
                {
                    for (int x = Math.Max(0, sx - r); x <= Math.Min(cw - 1, sx + r); x++)
                    {
                        if (layer.Content.GetPixel(x, y).A > 0) return layer;
                    }
                }
            }
            return null;
        }

        private AnnotLayer HitLayerBounds(Point client)
        {
            if (_sel.IsEmpty) return null;
            PointF rel = new PointF(client.X - _sel.Left, client.Y - _sel.Top);
            for (int i = _layers.Count - 1; i >= 0; i--)
            {
                AnnotLayer layer = _layers[i];
                if (!IsLayerVisible(layer) || IsLayerLocked(layer) || layer.Content == null) continue;
                Rectangle b = layer.Bounds;
                PointF local = RotatePoint(rel, LayerCenter(layer), -layer.Angle);
                if (local.X >= b.Left && local.X < b.Right &&
                    local.Y >= b.Top && local.Y < b.Bottom) return layer;
            }
            return null;
        }

        private void ResampleWorkAndBase()
        {
            // 从冻结屏幕按当前选框重新采样底图，并把图层重新合成进工作位图。
            if (_screen == null) return;
            Rectangle r = _sel;
            r.Intersect(new Rectangle(0, 0, _screen.Width, _screen.Height));
            if (r.Width < 1 || r.Height < 1) return;
            Bitmap newWork = _screen.Clone(r, PixelFormat.Format32bppArgb);
            Bitmap newBase = _screen.Clone(r, PixelFormat.Format32bppArgb);
            Bitmap oldWork = _work;
            Bitmap oldBase = _base;
            _work = newWork;
            _base = newBase;
            if (oldWork != null) oldWork.Dispose();
            if (oldBase != null) oldBase.Dispose();
            RebuildWorkFromLayers();
        }

        private void MouseModeDown(MouseEventArgs e)
        {
            AnnotLayer hit = _cursorActive ? HitLayer(e.Location) : null;
            if (hit == null && _cursorActive) hit = HitLayerBounds(e.Location);
            _selectedLayer = hit;
            if (hit != null)
            {
                _selectedGroup = null;
                _activeGroup = hit.Group;
                _layerDragging = true;
                _layerDragPoint = e.Location;
                _layerDragStartBounds = hit.Bounds;
                PushLayerUndo();
                Cursor = Cursors.SizeAll;
            }
            else
            {
                // 未命中图层：拖动选框内部，整体移动选区。
                _selDragging = true;
                _selDragPoint = e.Location;
                _selDragStartRect = _sel;
                _selDragStartScreenRect = SelectedScreenRect;
                Capture = true;
                Cursor = Cursors.SizeAll;
            }
            ShowOptionsForSelectedLayer();
            RefreshLayerPanel();
            Invalidate();
        }

        private void BeginLayerResize(int handle, Point point)
        {
            if (_selectedLayer == null || IsLayerLocked(_selectedLayer)) return;
            _layerResizing = true;
            _layerResizeHandle = handle;
            _layerResizePoint = point;
            _layerResizeStartBounds = _selectedLayer.Bounds;
            PushLayerUndo();
            Cursor = CursorForHandle(handle);
            Capture = true;
            Invalidate();
        }

        private void UpdateLayerResize(Point point)
        {
            if (!_layerResizing || _selectedLayer == null) return;
            int dx = point.X - _layerResizePoint.X;
            int dy = point.Y - _layerResizePoint.Y;
            float angle = -_selectedLayer.Angle;
            float cos = (float)Math.Cos(angle * Math.PI / 180.0);
            float sin = (float)Math.Sin(angle * Math.PI / 180.0);
            int localDx = (int)Math.Round(dx * cos - dy * sin);
            int localDy = (int)Math.Round(dx * sin + dy * cos);
            Rectangle r = ResizeRect(_layerResizeStartBounds, _layerResizeHandle, localDx, localDy);
            if (r.Width < 4 || r.Height < 4) return;
            _selectedLayer.Bounds = r;
            RebuildWorkFromLayers();
            Invalidate();
        }

        private void BeginLayerRotate(Point point)
        {
            if (_selectedLayer == null || IsLayerLocked(_selectedLayer)) return;
            EndMarkerInteraction();
            _layerRotating = true;
            _layerResizing = false;
            _layerDragging = false;
            _layerRotateStartAngle = _selectedLayer.Angle;
            _layerRotateCenter = LayerClientCenter(_selectedLayer);
            _layerRotatePointerStart = PointerAngle(point, _layerRotateCenter);
            PushLayerUndo();
            Cursor = Cursors.Hand;
            Capture = true;
            Invalidate();
        }

        private static float PointerAngle(Point point, PointF center)
        {
            return (float)(Math.Atan2(point.Y - center.Y, point.X - center.X) * 180.0 / Math.PI);
        }

        private void UpdateLayerRotate(Point point)
        {
            if (!_layerRotating || _selectedLayer == null) return;
            float delta = PointerAngle(point, _layerRotateCenter) - _layerRotatePointerStart;
            if (IsShiftDown()) delta = (float)Math.Round(delta / 15f) * 15f;
            float angle = _layerRotateStartAngle + delta;
            while (angle < 0f) angle += 360f;
            while (angle >= 360f) angle -= 360f;
            _selectedLayer.Angle = angle;
            RebuildWorkFromLayers();
            Invalidate();
        }

        private void EndLayerRotate()
        {
            if (!_layerRotating) return;
            _layerRotating = false;
            Capture = false;
            RefreshLayerPanel();
            Invalidate();
        }

        private void DrawSelectedLayer(Graphics g)
        {
            if (_selectedLayer == null || !IsLayerVisible(_selectedLayer)) return;
            Rectangle r = LayerClientRect(_selectedLayer);
            PointF center = LayerClientCenter(_selectedLayer);
            GraphicsState state = g.Save();
            if (Math.Abs(_selectedLayer.Angle) > 0.01f)
            {
                g.TranslateTransform(center.X, center.Y);
                g.RotateTransform(_selectedLayer.Angle);
                g.TranslateTransform(-center.X, -center.Y);
            }

            bool locked = IsLayerLocked(_selectedLayer);
            using (Pen p = new Pen(locked ? Color.FromArgb(145, 148, 154) : Color.FromArgb(30, 136, 229), 1.4f))
            {
                p.DashStyle = DashStyle.Dash;
                g.DrawRectangle(p, r);
            }
            if (locked)
            {
                DrawLockBadge(g, new Point(r.Left + 8, r.Top + 8));
                g.Restore(state);
                return;
            }

            if (_tool == EditorTool.Mouse && _cursorActive && !_layerResizing && !_layerRotating)
            {
                Rectangle rotate = LayerRotateHandleRect(_selectedLayer);
                using (Pen p = new Pen(Color.FromArgb(30, 136, 229), 1.2f))
                    g.DrawLine(p, r.Left + r.Width / 2, r.Top, rotate.X + rotate.Width / 2, rotate.Bottom);
                using (SolidBrush b = new SolidBrush(Color.White))
                using (Pen p = new Pen(Color.FromArgb(30, 136, 229), 1.3f))
                {
                    g.FillEllipse(b, rotate);
                    g.DrawEllipse(p, rotate);
                    g.DrawArc(p, rotate.X + 3, rotate.Y + 3, rotate.Width - 6, rotate.Height - 6, 20, 300);
                }
                Rectangle[] hs = LayerHandles(_selectedLayer);
                using (SolidBrush b = new SolidBrush(Color.White))
                using (Pen p = new Pen(Color.FromArgb(30, 136, 229), 1.3f))
                {
                    foreach (Rectangle h in hs)
                    {
                        g.FillRectangle(b, h);
                        g.DrawRectangle(p, h);
                    }
                }
            }
            g.Restore(state);
        }

        private static void DrawLockBadge(Graphics g, Point at)
        {
            using (SolidBrush bg = new SolidBrush(Color.White))
                g.FillRectangle(bg, at.X - 2, at.Y - 2, 18, 18);
            using (Pen p = new Pen(Color.FromArgb(70, 74, 80), 1.2f))
            {
                g.DrawRectangle(p, at.X + 4, at.Y + 8, 10, 8);
                g.DrawArc(p, at.X + 6, at.Y + 2, 6, 8, 180, 180);
            }
        }

        private void DrawSelectedGroup(Graphics g)
        {
            if (_selectedGroup == null || !_selectedGroup.Visible) return;
            Rectangle r = GroupClientBounds(_selectedGroup);
            if (r.Width <= 0 || r.Height <= 0) return;
            using (Pen p = new Pen(Color.FromArgb(115, 30, 136, 229), 1.2f))
            {
                p.DashStyle = DashStyle.Dot;
                g.DrawRectangle(p, r);
            }
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(115, 30, 136, 229)))
                g.DrawString("组", _tipFont, brush, r.Left + 4, r.Top - 17);
        }

        private Rectangle GroupClientBounds(LayerGroup group)
        {
            Rectangle union = Rectangle.Empty;
            if (group == null) return union;
            foreach (AnnotLayer layer in group.Layers)
            {
                if (!IsLayerVisible(layer)) continue;
                Rectangle r = LayerClientRect(layer);
                if (r.Width <= 0 || r.Height <= 0) continue;
                union = union.Width <= 0 ? r : Rectangle.Union(union, r);
            }
            return union;
        }

        private Rectangle LayerClientRect(AnnotLayer layer)
        {
            return new Rectangle(_sel.Left + layer.Bounds.X, _sel.Top + layer.Bounds.Y,
                layer.Bounds.Width, layer.Bounds.Height);
        }

        private PointF LayerClientCenter(AnnotLayer layer)
        {
            Rectangle r = LayerClientRect(layer);
            return new PointF(r.X + r.Width / 2f, r.Y + r.Height / 2f);
        }

        private Rectangle LayerRotateHandleRect(AnnotLayer layer)
        {
            Rectangle r = LayerClientRect(layer);
            int cx = r.Left + r.Width / 2;
            return new Rectangle(cx - 6, r.Top - 28, 12, 12);
        }

        private Rectangle[] LayerHandles(AnnotLayer layer)
        {
            Rectangle r = LayerClientRect(layer);
            int s = 7;
            int cx = r.Left + r.Width / 2;
            int cy = r.Top + r.Height / 2;
            return new Rectangle[]
            {
                new Rectangle(r.Left - s / 2, r.Top - s / 2, s, s),
                new Rectangle(cx - s / 2, r.Top - s / 2, s, s),
                new Rectangle(r.Right - s / 2, r.Top - s / 2, s, s),
                new Rectangle(r.Right - s / 2, cy - s / 2, s, s),
                new Rectangle(r.Right - s / 2, r.Bottom - s / 2, s, s),
                new Rectangle(cx - s / 2, r.Bottom - s / 2, s, s),
                new Rectangle(r.Left - s / 2, r.Bottom - s / 2, s, s),
                new Rectangle(r.Left - s / 2, cy - s / 2, s, s)
            };
        }

        private static bool ContainsPoint(Rectangle r, PointF p)
        {
            return p.X >= r.Left && p.X <= r.Right && p.Y >= r.Top && p.Y <= r.Bottom;
        }

        private int HitLayerHandle(Point p)
        {
            if (_tool != EditorTool.Mouse || _selectedLayer == null ||
                !IsLayerVisible(_selectedLayer) || IsLayerLocked(_selectedLayer))
                return -1;
            PointF local = RotatePoint(new PointF(p.X, p.Y),
                LayerClientCenter(_selectedLayer), -_selectedLayer.Angle);
            Rectangle rotate = LayerRotateHandleRect(_selectedLayer);
            rotate.Inflate(4, 4);
            if (ContainsPoint(rotate, local)) return 8;

            Rectangle[] hs = LayerHandles(_selectedLayer);
            for (int i = 0; i < hs.Length; i++)
            {
                Rectangle r = hs[i];
                r.Inflate(3, 3);
                if (ContainsPoint(r, local)) return i;
            }
            return -1;
        }

        private bool HasWorkChanges()
        {
            if (_work == null || _base == null) return false;
            if (_work.Width != _base.Width || _work.Height != _base.Height) return true;

            Rectangle rect = new Rectangle(0, 0, _work.Width, _work.Height);
            BitmapData workData = null;
            BitmapData baseData = null;
            try
            {
                workData = _work.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                baseData = _base.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                int stride = workData.Stride;
                if (stride != baseData.Stride) return true;

                byte[] workRow = new byte[stride];
                byte[] baseRow = new byte[stride];
                for (int y = 0; y < _work.Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(workData.Scan0, y * stride), workRow, 0, stride);
                    Marshal.Copy(IntPtr.Add(baseData.Scan0, y * stride), baseRow, 0, stride);
                    for (int i = 0; i < stride; i++)
                    {
                        if (workRow[i] != baseRow[i]) return true;
                    }
                }
                return false;
            }
            finally
            {
                if (workData != null) _work.UnlockBits(workData);
                if (baseData != null) _base.UnlockBits(baseData);
            }
        }

        private void UndoWork()
        {
            bool pendingLine = (_markerLineActive && _markerLayer == null) ||
                               (_penLineActive && !_penLineStarted);
            EndMarkerInteraction();
            if (pendingLine)
            {
                Invalidate();
                return;
            }

            if (_editUndo.Count == 0 || _work == null) return;
            Bitmap last = _editUndo[_editUndo.Count - 1];
            _editUndo.RemoveAt(_editUndo.Count - 1);
            List<GroupSnapshot> layers = _editUndoLayers.Count > 0
                ? _editUndoLayers[_editUndoLayers.Count - 1] : null;
            if (_editUndoLayers.Count > 0) _editUndoLayers.RemoveAt(_editUndoLayers.Count - 1);

            _editRedo.Add((Bitmap)_work.Clone());
            _editRedoLayers.Add(SnapshotLayers());
            Bitmap old = _work;
            _work = last;
            old.Dispose();
            RestoreLayers(layers);

            UpdateToolButtons();
            Invalidate();
        }

        private void RedoWork()
        {
            bool pendingLine = (_markerLineActive && _markerLayer == null) ||
                               (_penLineActive && !_penLineStarted);
            EndMarkerInteraction();
            if (pendingLine)
            {
                Invalidate();
                return;
            }

            if (_editRedo.Count == 0 || _work == null) return;
            Bitmap next = _editRedo[_editRedo.Count - 1];
            _editRedo.RemoveAt(_editRedo.Count - 1);
            List<GroupSnapshot> layers = _editRedoLayers.Count > 0
                ? _editRedoLayers[_editRedoLayers.Count - 1] : null;
            if (_editRedoLayers.Count > 0) _editRedoLayers.RemoveAt(_editRedoLayers.Count - 1);

            _editUndo.Add((Bitmap)_work.Clone());
            _editUndoLayers.Add(SnapshotLayers());
            Bitmap old = _work;
            _work = next;
            old.Dispose();
            RestoreLayers(layers);

            UpdateToolButtons();
            Invalidate();
        }

        private void CopyWork()
        {
            EndMarkerInteraction();
            if (_work == null) return;
            try
            {
                Clipboard.SetImage(new Bitmap(_work));
                ResultMessage = "截图已复制到剪贴板。";
                Confirmed = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("复制失败：" + ex.Message, "SnapPin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void CopyFileWork()
        {
            EndMarkerInteraction();
            if (_work == null) return;
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "SnapPin");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "SnapPin_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
                _work.Save(file, ImageFormat.Png);

                DataObject data = new DataObject();
                data.SetData(DataFormats.FileDrop, new string[] { file });
                data.SetData(DataFormats.Bitmap, true, new Bitmap(_work));
                Clipboard.SetDataObject(data, true);

                ResultMessage = "已复制为文件，可直接粘贴到资源管理器。";
                Confirmed = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("复制文件失败：" + ex.Message, "SnapPin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void SaveWork()
        {
            EndMarkerInteraction();
            if (_work == null) return;
            try
            {
                AppSettings cfg = AppSettings.Current;
                string dir = cfg.EnsureSaveDir();
                string file = Path.Combine(dir, "SnapPin_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
                _work.Save(file, ImageFormat.Png);
                ResultMessage = "已保存到 " + file;
                Confirmed = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存失败：" + ex.Message, "SnapPin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void PinWork()
        {
            EndMarkerInteraction();
            if (_work == null) return;
            PinForm pin = new PinForm((Bitmap)_work.Clone(), SelectedScreenRect);
            pin.Show();
            ResultMessage = "已贴到屏幕上。";
            Confirmed = true;
            Close();
        }

        private void MountWork()
        {
            EndMarkerInteraction();
            if (_work == null) return;
            MountForm mount = new MountForm((Bitmap)_work.Clone(), Screen.FromRectangle(SelectedScreenRect));
            mount.Show();
            ResultMessage = "已挂载到屏幕顶部，鼠标移上去可展开。";
            Confirmed = true;
            Close();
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

        private static GraphicsPath RoundRectPath(RectangleF r, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (r.Width < 1f || r.Height < 1f)
            {
                path.AddRectangle(new RectangleF(
                    Math.Min(r.X, r.Right), Math.Min(r.Y, r.Bottom),
                    Math.Max(0f, Math.Abs(r.Width)), Math.Max(0f, Math.Abs(r.Height))));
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

        private static void DrawInlineArrow(Graphics g, Pen p, PointF a, PointF b, bool both)
        {
            double angle = Math.Atan2(b.Y - a.Y, b.X - a.X);
            float len = 10f + p.Width * 3f;
            float spread = 0.42f;

            g.DrawLine(p, a, b);
            DrawInlineHead(g, p, b, angle, len, spread);
            if (both) DrawInlineHead(g, p, a, angle + Math.PI, len, spread);
        }

        private static void DrawInlineCurvedArrow(Graphics g, Pen p, PointF a, PointF b)
        {
            DrawInlineCurvedArrow(g, p, a, b, 0.34f);
        }

        private static void DrawInlineCurvedArrow(Graphics g, Pen p, PointF a, PointF b, float bend)
        {
            float dx = b.X - a.X;
            float dy = b.Y - a.Y;
            PointF c1 = new PointF(a.X + dx * 0.28f - dy * bend, a.Y + dy * 0.28f + dx * bend);
            PointF c2 = new PointF(a.X + dx * 0.72f - dy * bend, a.Y + dy * 0.72f + dx * bend);
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddBezier(a, c1, c2, b);
                g.DrawPath(p, path);
            }
            float len = 10f + p.Width * 3f;
            DrawInlineHead(g, p, b, (float)Math.Atan2(b.Y - c2.Y, b.X - c2.X), len, 0.42f);
        }

        private static void DrawInlineHead(Graphics g, Pen p, PointF tip, double angle, float len, float spread)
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

        private void Confirm()
        {
            if (_mode == CaptureMode.Rect)
            {
                EnterEditMode();
                return;
            }

            Rectangle r = _sel;
            r.Intersect(new Rectangle(0, 0, _screen.Width, _screen.Height));
            if (r.Width < 2 || r.Height < 2) return;

            SelectedBitmap = _screen.Clone(r, PixelFormat.Format32bppArgb);
            SelectedScreenRect = new Rectangle(r.X + _screenBounds.X, r.Y + _screenBounds.Y,
                r.Width, r.Height);
            Confirmed = true;
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (Active == this) Active = null;
            if (disposing)
            {
                if (_colorPicker != null && !_colorPicker.IsDisposed)
                    _colorPicker.Close();
                _colorPicker = null;
                if (_badgeFont != null) _badgeFont.Dispose();
                if (_tipFont != null) _tipFont.Dispose();
                if (_screen != null) _screen.Dispose();
                if (_work != null) _work.Dispose();
                if (_base != null) _base.Dispose();
                foreach (Bitmap b in _editUndo) b.Dispose();
                _editUndo.Clear();
                foreach (Bitmap b in _editRedo) b.Dispose();
                _editRedo.Clear();
                if (_optionsMenu != null) _optionsMenu.Dispose();
                if (_layerPanel != null) _layerPanel.Dispose();
                if (_toolbar != null) _toolbar.Dispose();
                if (_optionsBar != null) _optionsBar.Dispose();
                if (_actionBefore != null)
                {
                    _actionBefore.Dispose();
                    _actionBefore = null;
                }
                ClearLayers();
                if (_caretTimer != null)
                {
                    _caretTimer.Stop();
                    _caretTimer.Dispose();
                }
                if (_textInput != null)
                {
                    Controls.Remove(_textInput);
                    _textInput.Dispose();
                    _textInput = null;
                }
                DisposeMarkerLayer();
            }
            base.Dispose(disposing);
        }
    }
}
