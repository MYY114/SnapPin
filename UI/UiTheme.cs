using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SnapPin
{
    internal static class UiTheme
    {
        internal static readonly Color Accent = Color.FromArgb(39, 93, 220);
        internal static readonly Color Ink = Color.FromArgb(29, 40, 61);
        internal static readonly Color Muted = Color.FromArgb(86, 101, 125);
        internal static readonly Color Line = Color.FromArgb(215, 223, 234);
        internal static readonly Color Surface = Color.FromArgb(245, 248, 252);
        internal static readonly Color Selected = Color.FromArgb(226, 237, 255);
        internal static readonly Color Danger = Color.FromArgb(193, 52, 64);

        // 两个工具条共用边缘，接缝处只填充，不重复画边。
        internal static GraphicsPath ToolbarPath(RectangleF r, float radius, bool top, bool bottom, bool border = false)
        {
            var path = new GraphicsPath();
            float d = Math.Min(2 * radius, Math.Min(r.Width, r.Height));
            if (d <= 0) return path;
            if (!top)
            {
                path.AddLine(r.Left, r.Top, r.Left, r.Bottom - d / 2);
                path.AddArc(r.Left, r.Bottom - d, d, d, 180, -90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 90, -90);
                path.AddLine(r.Right, r.Bottom - d / 2, r.Right, r.Top);
            }
            else
            {
                if (!bottom) path.AddLine(r.Left, r.Bottom, r.Left, r.Top + d / 2);
                path.AddArc(r.Left, r.Top, d, d, 180, 90);
                path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
                if (bottom)
                {
                    path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                    path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
                }
                else path.AddLine(r.Right, r.Top + d / 2, r.Right, r.Bottom);
            }
            if (!border || top && bottom) path.CloseFigure();
            return path;
        }

        internal static GraphicsPath Round(Rectangle rect, int radius)
        {
            int d = Math.Max(1, Math.Min(radius * 2, Math.Min(rect.Width, rect.Height)));
            var path = new GraphicsPath();
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        internal static void Fill(Graphics g, Rectangle r, int radius, Color color, Color? border = null)
        {
            using (var path = Round(r, radius))
            using (var fill = new SolidBrush(color))
            {
                g.FillPath(fill, path);
                if (border.HasValue)
                    using (var outline = new Pen(border.Value)) g.DrawPath(outline, path);
            }
        }

        internal static void DrawNavIcon(Graphics g, int index, Point location, Color color)
        {
            GraphicsState state = g.Save();
            g.TranslateTransform(location.X, location.Y);
            using (var p = new Pen(color, 1.55f))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                switch (index)
                {
                    case 0:
                        g.DrawLine(p, 2, 5, 6, 5);
                        g.DrawLine(p, 11, 5, 18, 5);
                        g.DrawEllipse(p, 6, 2.5f, 5, 5);
                        g.DrawLine(p, 2, 15, 10, 15);
                        g.DrawLine(p, 15, 15, 18, 15);
                        g.DrawEllipse(p, 10, 12.5f, 5, 5);
                        break;
                    case 1:
                        using (var path = Round(new Rectangle(1, 4, 18, 12), 3)) g.DrawPath(p, path);
                        for (int x = 4; x <= 16; x += 4) g.DrawLine(p, x, 8, x, 8.5f);
                        g.DrawLine(p, 6, 12, 14, 12);
                        break;
                    case 2:
                        g.DrawLine(p, 1, 2, 19, 2);
                        g.DrawLine(p, 6, 2, 6, 6);
                        g.DrawLine(p, 14, 2, 14, 6);
                        using (var path = Round(new Rectangle(3, 6, 14, 11), 2)) g.DrawPath(p, path);
                        g.DrawLine(p, 7, 10, 13, 10);
                        break;
                    case 3:
                        using (var path = Round(new Rectangle(2, 2, 12, 12), 3)) g.DrawPath(p, path);
                        g.DrawLines(p, new[] { new Point(17, 7), new Point(18, 8), new Point(18, 17),
                            new Point(17, 18), new Point(8, 18), new Point(7, 17) });
                        g.DrawLine(p, 6, 8, 10, 8);
                        g.DrawLine(p, 8, 6, 8, 10);
                        break;
                    default:
                        g.DrawEllipse(p, 2, 2, 16, 16);
                        g.DrawLine(p, 10, 9, 10, 14);
                        g.DrawLine(p, 10, 6, 10, 6.35f);
                        break;
                }
            }
            g.Restore(state);
        }
    }

    // 保留 Button 的键盘导航、DialogResult 和辅助功能语义。
    internal sealed class ActionButton : Button
    {
        public bool Primary { get; set; }
        public int NavIndex { get; set; } = -1;
        private bool _hover, _pressed;

        public ActionButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            ForeColor = UiTheme.Ink;
            BackColor = Color.White;
            Cursor = Cursors.Hand;
            DoubleBuffered = true;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = _pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _pressed = e.Button == MouseButtons.Left; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; base.OnMouseUp(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent?.BackColor ?? Color.White);
            bool nav = NavIndex >= 0;
            Color bg = Primary ? UiTheme.Accent : BackColor;
            Color text = Primary ? Color.White : ForeColor;
            if (!Enabled) { bg = UiTheme.Surface; text = UiTheme.Muted; }
            else if (_pressed) bg = Primary ? Color.FromArgb(23, 61, 163) : UiTheme.Selected;
            else if (_hover) bg = Primary ? Color.FromArgb(28, 77, 200) : Color.FromArgb(234, 240, 249);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            UiTheme.Fill(g, r, 7, bg, Primary || nav ? (Color?)null : UiTheme.Line);
            if (nav)
            {
                UiTheme.DrawNavIcon(g, NavIndex, new Point(14, (Height - 20) / 2), text);
                r.X = 46;
                r.Width -= 50;
            }
            TextRenderer.DrawText(g, Text, Font, r, text, TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                (nav ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter));
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -4, -4), text, bg);
        }
    }
}
