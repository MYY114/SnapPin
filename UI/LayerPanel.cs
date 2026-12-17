using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>图层组/控件的一行展示数据。组行可折叠，隐藏组只显示一个小图标。</summary>
    internal sealed class LayerRowData
    {
        public string Name;
        public Color Ink;
        public bool Visible = true;
        public bool IsGroup;
        public bool Expanded = true;
        public bool HasChildren;
        public bool IsActiveGroup;
        public int ChildCount;
        public bool Locked;
        public bool ParentLocked;
        public object Group;
        public object Layer;
    }

    /// <summary>
    /// 截图编辑器右侧的分组图层面板：
    /// 组头显示名称、数量和显隐，子控件缩进显示；隐藏组折叠成小图标。
    /// </summary>
    internal sealed class LayerPanel : Control
    {
        private const int RowHeight = 28;
        private const int HeaderHeight = 38;
        private const int FooterHeight = 42;
        private static readonly int[] ButtonWidths = { 42, 29, 29, 42, 44 };
        private static readonly string[] Labels = { "复制", "↑", "↓", "删除", "改名" };
        private readonly ToolTip _tip = new ToolTip { InitialDelay = 420, ReshowDelay = 100 };
        private string _hint = "";
        private const int VisibleRows = 7;

        private readonly List<LayerRowData> _rows = new List<LayerRowData>();
        private readonly Font _titleFont = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
        private readonly Font _rowFont = new Font("Microsoft YaHei UI", 9f);
        private readonly Font _smallFont = new Font("Microsoft YaHei UI", 8f);
        private int _selected = -1;
        private int _scroll;
        private int _hoverRow = -1;
        private int _hoverButton = -1;
        private bool _hoverAddGroup;
        private bool _hoverClose;
        private bool _dragArmed;
        private bool _draggingRow;
        private int _dragFromRow = -1;
        private int _dragTargetRow = -1;
        private bool _dragAfter;
        private Point _dragStart;

        public event Action<int> RowSelected;
        public event Action<int> VisibilityToggled;
        public event Action<int> LockToggled;
        public event Action<int> ExpandToggled;
        public event Action AddGroupClicked;
        public event Action DuplicateClicked;
        public event Action<int> DeleteClicked;
        public event Action<int, int> MoveRequested;
        public event Action<int> RenameRequested;
        public event Action<int> EditRequested;
        public event Action CloseClicked;
        public event Action<int, int, bool> RowMoveRequested;

        public LayerPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            Font = _rowFont;
            Width = 220;
            Height = HeaderHeight + RowHeight + FooterHeight;
            Cursor = Cursors.Default;
        }

        public int SelectedIndex { get { return _selected; } }

        public void SetRows(IList<LayerRowData> rows, int selected)
        {
            _rows.Clear();
            if (rows != null)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    LayerRowData row = rows[i];
                    if (row == null) continue;
                    _rows.Add(row);
                }
            }
            _selected = selected;
            if (_selected < 0 || _selected >= _rows.Count) _selected = -1;
            int visible = Math.Min(Math.Max(1, _rows.Count), VisibleRows);
            Height = HeaderHeight + visible * RowHeight + FooterHeight;
            ClampScroll();
            EnsureVisible(_selected);
            Invalidate();
        }

        public void SetSelected(int selected)
        {
            _selected = selected;
            if (_selected < 0 || _selected >= _rows.Count) _selected = -1;
            EnsureVisible(_selected);
            Invalidate();
        }

        private int RowAreaHeight { get { return Height - HeaderHeight - FooterHeight; } }
        private int VisibleRowCount { get { return Math.Max(1, RowAreaHeight / RowHeight); } }

        private void ClampScroll()
        {
            int max = Math.Max(0, _rows.Count - VisibleRowCount);
            _scroll = Math.Max(0, Math.Min(_scroll, max));
        }

        private void EnsureVisible(int index)
        {
            if (index < 0) return;
            if (index < _scroll) _scroll = index;
            else if (index >= _scroll + VisibleRowCount)
                _scroll = index - VisibleRowCount + 1;
            ClampScroll();
        }

        private Rectangle RowRect(int index)
        {
            int y = HeaderHeight + (index - _scroll) * RowHeight;
            return new Rectangle(4, y, Width - 8, RowHeight - 1);
        }

        private Rectangle EyeRect(int rowIndex)
        {
            Rectangle r = RowRect(rowIndex);
            return new Rectangle(r.Right - 28, r.Y + 2, 24, RowHeight - 3);
        }

        private Rectangle LockRect(int rowIndex)
        {
            Rectangle r = RowRect(rowIndex);
            return new Rectangle(r.Right - 52, r.Y + 4, 20, 20);
        }

        private Rectangle ChevronRect(int rowIndex)
        {
            Rectangle r = RowRect(rowIndex);
            return new Rectangle(r.X + 5, r.Y + 6, 16, 16);
        }

        private Rectangle AddGroupRect()
        {
            return new Rectangle(Width - 88, 7, 46, 22);
        }

        private Rectangle CloseRect()
        {
            return new Rectangle(Width - 30, 7, 22, 22);
        }

        private bool ButtonEnabled(int index)
        {
            if (_selected < 0 || _selected >= _rows.Count) return false;
            var row = _rows[_selected];
            return index == 4 || (!row.Locked && !row.ParentLocked);
        }

        private int ButtonAt(Point p)
        {
            if (p.Y < Height - FooterHeight + 6) return -1;
            int x = 8;
            int[] widths = ButtonWidths;
            for (int i = 0; i < widths.Length; i++)
            {
                if (p.X >= x && p.X <= x + widths[i] && p.Y >= Height - FooterHeight + 6 &&
                    p.Y <= Height - 6)
                    return i;
                x += widths[i] + 4;
            }
            return -1;
        }

        private int RowAt(Point p)
        {
            if (p.Y < HeaderHeight || p.Y >= Height - FooterHeight) return -1;
            int index = _scroll + (p.Y - HeaderHeight) / RowHeight;
            return index >= 0 && index < _rows.Count ? index : -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            Rectangle box = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = RoundedPath(box, 6f))
            using (SolidBrush fill = new SolidBrush(Color.White))
            using (Pen edge = new Pen(Color.FromArgb(215, 218, 223)))
            {
                g.FillPath(fill, path);
                g.DrawPath(edge, path);
            }

            using (SolidBrush title = new SolidBrush(Color.FromArgb(43, 45, 49)))
                g.DrawString("图层", _titleFont, title, 10, 10);

            int groupCount = 0;
            for (int i = 0; i < _rows.Count; i++)
                if (_rows[i].IsGroup) groupCount++;
            using (SolidBrush count = new SolidBrush(Color.FromArgb(135, 138, 143)))
                g.DrawString(groupCount + " 组", _smallFont, count, 10 + _titleFont.Height * 3, 13);

            Rectangle add = AddGroupRect();
            using (SolidBrush bg = new SolidBrush(_hoverAddGroup ? UiTheme.Selected : Color.FromArgb(244, 246, 249)))
                g.FillRectangle(bg, add);
            using (Pen edge = new Pen(Color.FromArgb(205, 216, 230)))
                g.DrawRectangle(edge, add);
            TextRenderer.DrawText(g, "+ 组", _smallFont, add,
                Color.FromArgb(30, 110, 190),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            Rectangle close = CloseRect();
            if (_hoverClose)
            {
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(255, 235, 235)))
                    g.FillRectangle(bg, close);
            }
            using (Pen p = new Pen(Color.FromArgb(145, 148, 154), 1.2f))
            {
                g.DrawLine(p, close.X + 7, close.Y + 7, close.Right - 7, close.Bottom - 7);
                g.DrawLine(p, close.Right - 7, close.Y + 7, close.X + 7, close.Bottom - 7);
            }

            int maxRow = Math.Min(_rows.Count, _scroll + VisibleRowCount);
            for (int i = _scroll; i < maxRow; i++)
            {
                Rectangle r = RowRect(i);
                LayerRowData row = _rows[i];
                bool selected = i == _selected;
                bool hover = i == _hoverRow && !selected;
                if (selected)
                    using (SolidBrush bg = new SolidBrush(UiTheme.Selected))
                        g.FillRectangle(bg, r);
                else if (hover)
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(241, 244, 248)))
                        g.FillRectangle(bg, r);

                if (row.IsGroup && !row.Visible)
                {
                    DrawHiddenGroupRow(g, r, row, i == _hoverRow);
                    continue;
                }

                if (row.IsGroup)
                    DrawGroupRow(g, r, row, i);
                else
                    DrawLayerRow(g, r, row);

                DrawEye(g, EyeRect(i), row.Visible, i == _hoverRow);
                DrawLock(g, LockRect(i), row.Locked || row.ParentLocked,
                    row.IsGroup && row.ParentLocked, i == _hoverRow);
            }

            if (_rows.Count == 0)
            {
                using (SolidBrush empty = new SolidBrush(Color.FromArgb(155, 158, 163)))
                    g.DrawString("暂无图层组", _rowFont, empty, 10, HeaderHeight + 8);
            }

            if (_rows.Count > VisibleRowCount)
            {
                int area = RowAreaHeight;
                int barH = Math.Max(18, area * VisibleRowCount / _rows.Count);
                int maxScroll = Math.Max(1, _rows.Count - VisibleRowCount);
                int thumbY = HeaderHeight + (area - barH) * _scroll / maxScroll;
                using (SolidBrush thumb = new SolidBrush(Color.FromArgb(190, 194, 199)))
                    g.FillRectangle(thumb, Width - 5, thumbY, 2, barH);
            }

            string[] labels = Labels;
            int[] widths = ButtonWidths;
            int x = 8;
            int y = Height - FooterHeight + 8;
            using (var line = new Pen(UiTheme.Line))
                g.DrawLine(line, 10, Height - FooterHeight + 2, Width - 10, Height - FooterHeight + 2);
            for (int i = 0; i < labels.Length; i++)
            {
                Rectangle br = new Rectangle(x, y, widths[i], 26);
                bool enabled = ButtonEnabled(i);
                bool active = enabled && i == _hoverButton;
                UiTheme.Fill(g, br, 5, active ? (i == 3 ? Color.MistyRose : UiTheme.Selected) : UiTheme.Surface);
                TextRenderer.DrawText(g, labels[i], _smallFont, br,
                    !enabled ? Color.FromArgb(157, 168, 183) : i == 3 ? UiTheme.Danger : UiTheme.Ink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                x += widths[i] + 4;
            }

            if (_draggingRow && _dragTargetRow >= 0 && _dragTargetRow < _rows.Count &&
                _dragFromRow >= 0 && _dragFromRow < _rows.Count)
            {
                Rectangle target = RowRect(_dragTargetRow);
                bool intoGroup = !_rows[_dragFromRow].IsGroup && _rows[_dragTargetRow].IsGroup;
                if (intoGroup)
                {
                    // 子控件拖到图层组标题时，整行高亮表示“放入该组”，而不是画组间插入线。
                    using (SolidBrush fill = new SolidBrush(Color.FromArgb(36, 30, 136, 229)))
                        g.FillRectangle(fill, target.X + 2, target.Y, target.Width - 4, target.Height - 1);
                    using (Pen p = new Pen(UiTheme.Accent, 1.5f))
                        g.DrawRectangle(p, target.X + 2, target.Y, target.Width - 5, target.Height - 2);
                }
                else
                {
                    int lineY = _dragAfter ? target.Bottom - 1 : target.Top;
                    using (Pen p = new Pen(UiTheme.Accent, 2f))
                        g.DrawLine(p, 5, lineY, Width - 5, lineY);
                }
            }
        }

        private void DrawHiddenGroupRow(Graphics g, Rectangle r, LayerRowData row, bool hover)
        {
            Rectangle icon = new Rectangle(r.X + 10, r.Y + 5, 18, 18);
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(232, 235, 240)))
                g.FillRectangle(fill, icon);
            using (Pen p = new Pen(Color.FromArgb(150, 155, 162), 1f))
            {
                g.DrawRectangle(p, icon.X, icon.Y + 3, icon.Width - 1, icon.Height - 4);
                g.DrawLine(p, icon.X + 4, icon.Y + 3, icon.X + 7, icon.Y + 1);
                g.DrawLine(p, icon.X + 7, icon.Y + 1, icon.X + 12, icon.Y + 3);
            }
            using (Pen p = new Pen(Color.FromArgb(190, 85, 85), 1.3f))
                g.DrawLine(p, icon.X + 2, icon.Bottom - 1, icon.Right - 1, icon.Y + 1);

            if (hover)
            {
                using (SolidBrush text = new SolidBrush(Color.FromArgb(120, 124, 130)))
                    g.DrawString(row.Name + "（已隐藏）", _smallFont, text,
                        icon.Right + 8, r.Y + 7);
            }
        }

        private void DrawGroupRow(Graphics g, Rectangle r, LayerRowData row, int index)
        {
            if (row.IsActiveGroup)
            {
                using (SolidBrush accent = new SolidBrush(UiTheme.Accent))
                    g.FillRectangle(accent, r.X, r.Y + 4, 2, RowHeight - 8);
            }

            Rectangle chevron = ChevronRect(index);
            using (Pen p = new Pen(Color.FromArgb(95, 100, 107), 1.2f))
            {
                if (row.Expanded)
                {
                    g.DrawLine(p, chevron.X + 4, chevron.Y + 6, chevron.X + 8, chevron.Y + 10);
                    g.DrawLine(p, chevron.X + 8, chevron.Y + 10, chevron.X + 12, chevron.Y + 6);
                }
                else
                {
                    g.DrawLine(p, chevron.X + 5, chevron.Y + 5, chevron.X + 9, chevron.Y + 9);
                    g.DrawLine(p, chevron.X + 9, chevron.Y + 9, chevron.X + 5, chevron.Y + 13);
                }
            }

            Rectangle folder = new Rectangle(r.X + 26, r.Y + 6, 16, 16);
            using (Pen p = new Pen(Color.FromArgb(130, 136, 144), 1f))
            {
                g.DrawRectangle(p, folder.X, folder.Y + 3, folder.Width - 1, folder.Height - 4);
                g.DrawLine(p, folder.X + 3, folder.Y + 3, folder.X + 6, folder.Y + 1);
                g.DrawLine(p, folder.X + 6, folder.Y + 1, folder.X + 10, folder.Y + 3);
            }

            DrawName(g, row, new Rectangle(r.X + 48, r.Y, r.Width - 128, r.Height));

            int childCount = row.ChildCount;
            if (childCount > 0)
            {
                string countText = childCount.ToString(System.Globalization.CultureInfo.CurrentCulture);
                using (SolidBrush count = new SolidBrush(Color.FromArgb(145, 149, 155)))
                    g.DrawString(countText, _smallFont, count, r.Right - 78, r.Y + 8);
            }
        }

        private void DrawLayerRow(Graphics g, Rectangle r, LayerRowData row)
        {
            Rectangle dot = new Rectangle(r.X + 29, r.Y + 9, 9, 9);
            Color color = row.Ink.IsEmpty ? UiTheme.Accent : row.Ink;
            using (var fill = new SolidBrush(row.Visible ? color : UiTheme.Line)) g.FillEllipse(fill, dot);
            using (var edge = new Pen(Color.FromArgb(42, 0, 0, 0))) g.DrawEllipse(edge, dot);
            DrawName(g, row, new Rectangle(r.X + 48, r.Y, r.Width - 104, r.Height));
        }

        private void DrawName(Graphics g, LayerRowData row, Rectangle r)
        {
            TextRenderer.DrawText(g, row.Name, _rowFont, r, row.Visible ? UiTheme.Ink : UiTheme.Muted,
                TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }

        private static void DrawLock(Graphics g, Rectangle box, bool locked, bool parentLocked, bool hover)
        {
            Color color = locked ? Color.FromArgb(50, 54, 60) : Color.FromArgb(158, 162, 168);
            using (Pen p = new Pen(color, 1.2f))
            {
                Rectangle body = new Rectangle(box.X + 5, box.Y + 9, 10, 8);
                g.DrawRectangle(p, body);
                if (locked)
                {
                    g.DrawArc(p, box.X + 7, box.Y + 3, 6, 8, 180, 180);
                    g.DrawLine(p, box.X + 7, box.Y + 7, box.X + 7, box.Y + 9);
                    g.DrawLine(p, box.X + 13, box.Y + 7, box.X + 13, box.Y + 9);
                }
                else
                {
                    g.DrawArc(p, box.X + 8, box.Y + 2, 6, 8, 180, 180);
                    g.DrawLine(p, box.X + 14, box.Y + 6, box.X + 14, box.Y + 9);
                }
                if (parentLocked)
                    g.DrawLine(p, box.X + 3, box.Bottom - 2, box.X + 7, box.Bottom - 2);
            }
        }

        private static void DrawEye(Graphics g, Rectangle eye, bool visible, bool hover)
        {
            Color color = visible ? Color.FromArgb(60, 64, 70) : Color.FromArgb(160, 163, 168);
            using (Pen p = new Pen(color, 1f))
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(eye.X + 4, eye.Y + 6, eye.Width - 10, eye.Height - 12);
                g.DrawPath(p, path);
                using (SolidBrush pupil = new SolidBrush(color))
                    g.FillEllipse(pupil, eye.X + 10, eye.Y + 8, 5, 5);
            }
            if (!visible)
            {
                using (Pen p = new Pen(Color.FromArgb(190, 85, 85), 1.2f))
                    g.DrawLine(p, eye.X + 2, eye.Bottom - 4, eye.Right - 2, eye.Y + 4);
            }
        }

        private static GraphicsPath RoundedPath(Rectangle r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();

            if (CloseRect().Contains(e.Location))
            {
                if (CloseClicked != null) CloseClicked();
                return;
            }

            if (AddGroupRect().Contains(e.Location))
            {
                if (AddGroupClicked != null) AddGroupClicked();
                return;
            }

            int button = ButtonAt(e.Location);
            if (button >= 0)
            {
                if (!ButtonEnabled(button)) return;
                if (button == 0) { if (DuplicateClicked != null) DuplicateClicked(); }
                else if (button == 1) { if (MoveRequested != null) MoveRequested(_selected, -1); }
                else if (button == 2) { if (MoveRequested != null) MoveRequested(_selected, 1); }
                else if (button == 3) { if (DeleteClicked != null) DeleteClicked(_selected); }
                else if (button == 4) { if (RenameRequested != null) RenameRequested(_selected); }
                Invalidate();
                return;
            }

            int row = RowAt(e.Location);
            if (row < 0) return;
            LayerRowData data = _rows[row];
            if (data.IsGroup && !data.Visible)
            {
                if (VisibilityToggled != null) VisibilityToggled(row);
                return;
            }
            if (EyeRect(row).Contains(e.Location))
            {
                if (VisibilityToggled != null) VisibilityToggled(row);
                return;
            }
            if (LockRect(row).Contains(e.Location))
            {
                if (LockToggled != null) LockToggled(row);
                return;
            }
            if (data.IsGroup && ChevronRect(row).Contains(e.Location))
            {
                if (ExpandToggled != null) ExpandToggled(row);
                return;
            }
            _selected = row;
            if (RowSelected != null) RowSelected(row);
            _dragArmed = true;
            _draggingRow = false;
            _dragFromRow = row;
            _dragTargetRow = -1;
            _dragStart = e.Location;
            Capture = true;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;

            int fromRow = _dragFromRow;
            int targetRow = _dragTargetRow;
            bool after = _dragAfter;
            bool moved = _draggingRow && fromRow >= 0 && targetRow >= 0 &&
                         CanDrop(fromRow, targetRow);

            _dragArmed = false;
            _draggingRow = false;
            _dragFromRow = -1;
            _dragTargetRow = -1;
            _dragAfter = false;
            Capture = false;
            Invalidate();

            if (moved && RowMoveRequested != null)
                RowMoveRequested(fromRow, targetRow, after);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left || AddGroupRect().Contains(e.Location)) return;
            int row = RowAt(e.Location);
            if (row >= 0 && !EyeRect(row).Contains(e.Location) &&
                !LockRect(row).Contains(e.Location) &&
                !( _rows[row].IsGroup && ChevronRect(row).Contains(e.Location)))
            {
                _dragArmed = _draggingRow = false;
                _dragFromRow = _dragTargetRow = -1;
                Capture = false;
                if (EditRequested != null) EditRequested(row);
                else if (RenameRequested != null) RenameRequested(row);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int row = RowAt(e.Location);
            int button = ButtonAt(e.Location);
            bool add = AddGroupRect().Contains(e.Location);
            bool close = CloseRect().Contains(e.Location);

            if (_dragArmed && e.Button == MouseButtons.Left)
            {
                if (!_draggingRow)
                {
                    int dx = Math.Abs(e.X - _dragStart.X);
                    int dy = Math.Abs(e.Y - _dragStart.Y);
                    if (dx >= 4 || dy >= 4) _draggingRow = true;
                }
                if (_draggingRow)
                {
                    int target = RowAt(e.Location);
                    bool after = false;
                    if (target >= 0)
                    {
                        Rectangle tr = RowRect(target);
                        after = e.Y > tr.Top + tr.Height / 2;
                    }
                    if (target >= 0 && !CanDrop(_dragFromRow, target)) target = -1;
                    if (target != _dragTargetRow || after != _dragAfter)
                    {
                        _dragTargetRow = target;
                        _dragAfter = after;
                        Invalidate();
                    }
                    Cursor = Cursors.SizeNS;
                    return;
                }
            }

            string hint = add ? "新建图层组" : close ? "收起图层" :
                button >= 0 ? (button == 1 ? "上移" : button == 2 ? "下移" : Labels[button]) :
                row < 0 ? "" : EyeRect(row).Contains(e.Location) ? (_rows[row].Visible ? "隐藏" : "显示") :
                LockRect(row).Contains(e.Location) ? (_rows[row].ParentLocked ? "请先解锁图层组" :
                    _rows[row].Locked ? "解锁" : "锁定") : _rows[row].Name +
                (_rows[row].IsGroup ? "  ·  双击改名" : _rows[row].Locked || _rows[row].ParentLocked
                    ? "  ·  解锁后可编辑属性" : "  ·  双击编辑属性");
            if (hint != _hint) { _hint = hint; _tip.SetToolTip(this, hint); }
            if (row != _hoverRow || button != _hoverButton || add != _hoverAddGroup || close != _hoverClose)
            {
                _hoverClose = close;
                _hoverRow = row;
                _hoverButton = button;
                _hoverAddGroup = add;
            }
            Cursor = close || add || button >= 0 || row >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        private bool CanDrop(int from, int to)
        {
            if (from < 0 || to < 0 || from >= _rows.Count || to >= _rows.Count || from == to)
                return false;
            LayerRowData source = _rows[from];
            LayerRowData target = _rows[to];
            if (source.IsGroup)
            {
                if (!target.IsGroup) return false;
                return !source.Locked && !target.Locked;
            }
            if (source.Locked || source.ParentLocked) return false;
            if (target.IsGroup)
            {
                // 允许把子控件拖到其他（或当前）图层组的标题行，直接放入该组末尾。
                return target.Visible && !target.Locked && source.Group != null;
            }
            if (target.Locked || target.ParentLocked) return false;
            if (source.Group == null || target.Group == null) return false;
            return true;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_dragArmed || _draggingRow) return;
            if (_hoverRow != -1 || _hoverButton != -1 || _hoverAddGroup || _hoverClose)
            {
                _hoverRow = -1;
                _hoverButton = -1;
                _hoverAddGroup = false;
                _hoverClose = false;
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_rows.Count <= VisibleRowCount) return;
            _scroll -= Math.Sign(e.Delta);
            ClampScroll();
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _tip.Dispose();
                _titleFont.Dispose();
                _rowFont.Dispose();
                _smallFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>图层窗口收起后显示的图标按钮，点击重新展开面板。</summary>
    internal sealed class LayerPanelToggleButton : Button
    {
        private bool _hover;

        public LayerPanelToggleButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Text = "";
            AccessibleName = "显示图层面板";
            Size = new Size(30, 30);
            Cursor = Cursors.Hand;
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle box = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = RoundedPath(box, 6f))
            using (SolidBrush fill = new SolidBrush(_hover
                ? UiTheme.Selected : Color.White))
            using (Pen edge = new Pen(Color.FromArgb(205, 216, 230), 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(edge, path);
            }

            int left = (Width - 18) / 2;
            int top = (Height - 16) / 2;
            using (SolidBrush plate = new SolidBrush(Color.FromArgb(232, 244, 255)))
                g.FillRectangle(plate, left + 5, top + 3, 12, 8);
            using (Pen p = new Pen(Color.FromArgb(70, 100, 135), 1.2f))
            {
                g.DrawRectangle(p, left + 2, top + 6, 12, 8);
                g.DrawRectangle(p, left + 5, top + 3, 12, 8);
                g.DrawLine(p, left + 2, top + 15, left + 14, top + 15);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
        }

        private static GraphicsPath RoundedPath(Rectangle r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2f;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}
