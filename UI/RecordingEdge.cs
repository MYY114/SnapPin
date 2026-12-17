using System.Drawing;
using System.Windows.Forms;

namespace SnapPin
{
    // 指示条全部放在选区外。仅建立四条窄窗，避免额外的全屏透明图层。
    internal sealed class RecordingEdge : Form
    {
        private RecordingEdge(Rectangle bounds, Color color)
        {
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.None;
            BackColor = color;
            Bounds = bounds;
            ShowInTaskbar = false;
            TopMost = true;
            Opacity = 0.94;
        }

        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT
                cp.ExStyle |= 0x08000000 | 0x80 | 0x20;
                return cp;
            }
        }

        internal static void ShowBounds(Form owner, Rectangle r)
        {
            var edges = new[] {
                new Rectangle(r.Left-2,r.Top-2,r.Width+4,2),
                new Rectangle(r.Left-2,r.Bottom,r.Width+4,2),
                new Rectangle(r.Left-2,r.Top,2,r.Height),
                new Rectangle(r.Right,r.Top,2,r.Height)
            };
            foreach (var edge in edges)
            {
                var visible = Rectangle.Intersect(SystemInformation.VirtualScreen,edge);
                if (visible.Width <= 0 || visible.Height <= 0) continue;
                new RecordingEdge(visible,UiTheme.Accent).Show(owner);
            }
        }
    }
}
