using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>
    /// 截图编辑器右侧的轻量图层面板：显示 / 隐藏、选择、重命名、复制、上下移动和删除。
    /// 列表按“最上层在最前”显示；0 号行对应最上层。
    /// </summary>
    internal sealed class LayerPanel : Control
    {
        private sealed class Row
        {
            public string Name;
            public bool Visible;
        }

        private const int RowHeight = 28;
        private const int HeaderHeight = 34;
        private const int FooterHeight = 38;
        private const int VisibleRows = 7;

        private readonly List<Row> _rows = new List<Row>();
        private readonly Font _titleFont = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
        private readonly Font _rowFont = new Font("Microsoft YaHei UI", 9f);
        private int _selected = -1;
        private int _scroll;
        private int _hoverRow = -1;
        private int _hoverButton = -1;

        public event Action<int> LayerSelected;
        public event Action<int> VisibilityToggled;
        public event Action DuplicateClicked;
        public event Action<int> DeleteClicked;
        public event Action<int, int> MoveRequested;
        public event Action<int> RenameRequested;

        public LayerPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(250, 250, 251);
            Font = _rowFont;
            Width = 190;
            Height = HeaderHeight + RowHeight * VisibleRows + FooterHeight;
            Cursor = Cursors.Default;
        }

        public int SelectedIndex { get { return _selected; } }

        public void SetRows(IList<string> names, IList<bool> visible, int selected)
        {
            _rows.Clear();
            for (int i = 0; i < names.Count; i++)
            {
                Row row = new Row();
                row.Name = names[i] ?? "";
                row.Visible = i < visible.Count ? visible[i] : true;
                _rows.Add(row);
            }
            _selected = selected;
            if (_selected < 0 || _selected >= _rows.Count) _selected = -1;
            int rows = Math.Min(Math.Max(1, _rows.Count), VisibleRows);
            Height = HeaderHeight + rows * RowHeight + FooterHeight;
            ClampScroll();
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
            // 左侧眼睛区域整列都可点，避免小图标难以命中。
            return new Rectangle(r.X, r.Y, 32, RowHeight - 1);
        }

        private int ButtonAt(Point p)
        {
            if (p.Y < Height - FooterHeight + 6) return -1;
            int x = 8;
            int[] widths = { 30, 30, 30, 34, 46 };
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
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(250, 250, 251)))
            using (Pen edge = new Pen(Color.FromArgb(215, 218, 223)))
            {
                g.FillPath(fill, path);
                g.DrawPath(edge, path);
            }

            using (SolidBrush title = new SolidBrush(Color.FromArgb(43, 45, 49)))
                g.DrawString("图层", _titleFont, title, 10, 9);
            using (SolidBrush count = new SolidBrush(Color.FromArgb(135, 138, 143)))
                g.DrawString(_rows.Count.ToString(), _rowFont, count, Width - 24, 12);

            int maxRow = Math.Min(_rows.Count, _scroll + VisibleRowCount);
            for (int i = _scroll; i < maxRow; i++)
            {
                Rectangle r = RowRect(i);
                bool selected = i == _selected;
                bool hover = i == _hoverRow && !selected;
                if (selected)
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(226, 239, 255)))
                        g.FillRectangle(bg, r);
                else if (hover)
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(241, 244, 248)))
                        g.FillRectangle(bg, r);

                // 眼睛图标；隐藏时加一条斜线。
                Rectangle eye = EyeRect(i);
                bool visible = _rows[i].Visible;
                using (Pen p = new Pen(visible ? Color.FromArgb(60, 64, 70) : Color.FromArgb(160, 163, 168), 1f))
                using (GraphicsPath eyePath = new GraphicsPath())
                {
                    eyePath.AddEllipse(eye.X, eye.Y + 3, eye.Width, eye.Height - 6);
                    g.DrawPath(p, eyePath);
                    using (SolidBrush pupil = new SolidBrush(p.Color))
                        g.FillEllipse(pupil, eye.X + 6, eye.Y + 5, 5, 5);
                }
                if (!visible)
                {
                    using (Pen p = new Pen(Color.FromArgb(190, 85, 85), 1.2f))
                        g.DrawLine(p, eye.X + 1, eye.Y + 12, eye.X + eye.Width - 1, eye.Y + 2);
                }

                using (SolidBrush text = new SolidBrush(
                    visible ? Color.FromArgb(38, 40, 44) : Color.FromArgb(165, 168, 173)))
                {
                    g.DrawString(_rows[i].Name, _rowFont, text,
                        r.X + 32, r.Y + (RowHeight - _rowFont.Height) / 2f);
                }
            }

            if (_rows.Count == 0)
            {
                using (SolidBrush empty = new SolidBrush(Color.FromArgb(155, 158, 163)))
                    g.DrawString("暂无标注图层", _rowFont, empty, 10, HeaderHeight + 8);
            }

            // 滚轮滚动条（只在超过可见行时出现）。
            if (_rows.Count > VisibleRowCount)
            {
                int area = RowAreaHeight;
                int barH = Math.Max(18, area * VisibleRowCount / _rows.Count);
                int maxScroll = Math.Max(1, _rows.Count - VisibleRowCount);
                int thumbY = HeaderHeight + (area - barH) * _scroll / maxScroll;
                using (SolidBrush thumb = new SolidBrush(Color.FromArgb(190, 194, 199)))
                    g.FillRectangle(thumb, Width - 5, thumbY, 2, barH);
            }

            // 底栏按钮。
            string[] labels = { "+", "↑", "↓", "×", "改名" };
            int[] widths = { 30, 30, 30, 34, 46 };
            int x = 8;
            int y = Height - FooterHeight + 6;
            for (int i = 0; i < labels.Length; i++)
            {
                Rectangle br = new Rectangle(x, y, widths[i], 22);
                bool active = i == _hoverButton;
                using (SolidBrush bg = new SolidBrush(active ? Color.FromArgb(226, 239, 255) : Color.FromArgb(244, 246, 249)))
                    g.FillRectangle(bg, br);
                using (Pen edge = new Pen(Color.FromArgb(218, 221, 226)))
                    g.DrawRectangle(edge, br);
                TextRenderer.DrawText(g, labels[i], _rowFont, br,
                    Color.FromArgb(70, 74, 80),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                x += widths[i] + 4;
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

            int button = ButtonAt(e.Location);
            if (button >= 0)
            {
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
            if (EyeRect(row).Contains(e.Location))
            {
                if (VisibilityToggled != null) VisibilityToggled(row);
                return;
            }
            _selected = row;
            if (LayerSelected != null) LayerSelected(row);
            Invalidate();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int row = RowAt(e.Location);
            if (row >= 0 && !EyeRect(row).Contains(e.Location) && RenameRequested != null)
                RenameRequested(row);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int row = RowAt(e.Location);
            int button = ButtonAt(e.Location);
            if (row != _hoverRow || button != _hoverButton)
            {
                _hoverRow = row;
                _hoverButton = button;
                Cursor = button >= 0 || row >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverRow != -1 || _hoverButton != -1)
            {
                _hoverRow = -1;
                _hoverButton = -1;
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
                _titleFont.Dispose();
                _rowFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
