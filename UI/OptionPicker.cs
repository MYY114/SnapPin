using System.Drawing;
using System.Windows.Forms;

namespace SnapPin
{
    // 使用系统下拉列表，保留键盘选择与辅助功能。
    internal sealed class OptionPicker : ComboBox
    {
        internal OptionPicker(string label)
        {
            AccessibleName = label;
            DrawMode = DrawMode.OwnerDrawFixed;
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Flat;
            BackColor = UiTheme.Surface;
            ForeColor = UiTheme.Ink;
            ItemHeight = 23;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            SelectedIndexChanged += delegate { Invalidate(); };
            GotFocus += delegate { Invalidate(); };
            LostFocus += delegate { Invalidate(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Color.White);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var bounds = new Rectangle(0,0,Width-1,Height-1);
            UiTheme.Fill(g,bounds,5,UiTheme.Surface,Focused ? UiTheme.Accent : UiTheme.Line);
            int x = Width-15, y = Height/2;
            using (var pen = new Pen(UiTheme.Muted,1.5f))
                g.DrawLines(pen,new[]{new Point(x-4,y-2),new Point(x,y+2),new Point(x+4,y-2)});
            TextRenderer.DrawText(g,GetItemText(SelectedItem),Font,new Rectangle(7,0,Width-29,Height),
                Enabled ? UiTheme.Ink : UiTheme.Muted,TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            int index = e.Index < 0 ? SelectedIndex : e.Index;
            if (index < 0 || index >= Items.Count) return;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            var bounds = e.Bounds;
            using (var fill = new SolidBrush(selected ? UiTheme.Selected : BackColor))
                e.Graphics.FillRectangle(fill,bounds);
            bounds.Inflate(-5,0);
            TextRenderer.DrawText(e.Graphics,GetItemText(Items[index]),Font,bounds,
                !Enabled ? UiTheme.Muted : selected ? UiTheme.Accent : ForeColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if ((e.State & DrawItemState.Focus) != 0) e.DrawFocusRectangle();
        }
    }
}
