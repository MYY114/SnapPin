using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SnapPin
{
    // 保留原始字节值，反复打开属性面板不会把 80/255 的笔迹量化为 79/255。
    internal sealed class OpacitySlider : Control
    {
        public const int DefaultMarkerAlpha = 80;
        private int _alpha = 255;
        public event Action<int> Changed;
        public int Alpha
        {
            get => _alpha;
            set
            {
                int next = Math.Max(0, Math.Min(255, value));
                if (_alpha == next) return;
                _alpha = next;
                Invalidate();
            }
        }
        public int MinimumPercent { get; set; }
        private int Percent => (_alpha * 100 + 127) / 255;
        private const int LeftEdge = 59;
        private int TrackWidth => Math.Max(1, Width - LeftEdge - 48);

        public OpacitySlider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Color.White;
            Cursor = Cursors.Hand;
            AccessibleName = "不透明度";
            AccessibleRole = AccessibleRole.Slider;
            AccessibleDescription = "拖动滑杆或用左右方向键调整不透明度";
            TabStop = true;
        }

        private void SetPercent(int value)
        {
            value = Math.Max(MinimumPercent, Math.Min(100, value));
            if (value == Percent) return;
            Alpha = (value * 255 + 50) / 100;
            Changed?.Invoke(Alpha);
        }

        private void Seek(int x) => SetPercent((int)Math.Round((x - LeftEdge) * 100d / TrackWidth));

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            if (e.X < LeftEdge - 9 || e.X > LeftEdge + TrackWidth + 9) return;
            Capture = true;
            Seek(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Capture && e.Button == MouseButtons.Left) Seek(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) Capture = false;
            base.OnMouseUp(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            return key == Keys.Left || key == Keys.Right || key == Keys.Home || key == Keys.End ||
                   base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Home) SetPercent(MinimumPercent);
            else if (e.KeyCode == Keys.End) SetPercent(100);
            else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)
                SetPercent(Percent + (e.KeyCode == Keys.Left ? -1 : 1) * (e.Shift ? 10 : 1));
            else { base.OnKeyDown(e); return; }
            e.SuppressKeyPress = true;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (e is HandledMouseEventArgs handled) handled.Handled = true;
            SetPercent(Percent + Math.Sign(e.Delta) * 5);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, "不透明度", Font, new Rectangle(0, 0, LeftEdge - 5, Height), UiTheme.Muted, flags);
            TextRenderer.DrawText(g, Percent + "%", Font, new Rectangle(Width - 40, 0, 40, Height),
                UiTheme.Ink, flags | TextFormatFlags.Right);
            int y = Height / 2;
            int x = LeftEdge + (int)Math.Round(TrackWidth * Percent / 100d);
            using (var p = new Pen(UiTheme.Line, 4f))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                g.DrawLine(p, LeftEdge, y, LeftEdge + TrackWidth, y);
                p.Color = UiTheme.Accent;
                g.DrawLine(p, LeftEdge, y, x, y);
            }
            if (Focused)
                using (var halo = new SolidBrush(UiTheme.Selected)) g.FillEllipse(halo, x - 9, y - 9, 18, 18);
            g.FillEllipse(Brushes.White, x - 5, y - 5, 10, 10);
            using (var ring = new Pen(UiTheme.Accent, 2)) g.DrawEllipse(ring, x - 5, y - 5, 10, 10);
        }
    }
}
