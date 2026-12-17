using System;
using System.IO;
using System.Drawing;
using System.Reflection;
using System.Drawing.Imaging;
using System.Windows.Forms;

internal static partial class Checks
{
    static void Render(Form f, string name, Action set = null)
    {
        // 只建立离屏布局，不激活窗口或抓桌面。
        IntPtr handle = f.Handle;
        typeof(Control).GetMethod("SetState", Flags).Invoke(f, new object[] { 2, true });
        try
        {
            f.CreateControl();
            f.PerformLayout();
            set?.Invoke();
            f.PerformLayout();
            using (var b = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(b, new Rectangle(Point.Empty, f.Size));
                b.Save(name + ".png", ImageFormat.Png);
            }
        }
        finally { typeof(Control).GetMethod("SetState", Flags).Invoke(f, new object[] { 2, false }); }
    }

    // 自制的离线样本，方便发现色板、标注、选框及图层面板的布局问题。
    static Bitmap Sample(int w, int h, int x, int y)
    {
        var b = Blank(w, h);
        using (var g = Graphics.FromImage(b))
        using (var title = new Font("Microsoft YaHei UI", 14, FontStyle.Bold))
        using (var label = new Font("Microsoft YaHei UI", 9))
        using (var number = new Font("Segoe UI", 19, FontStyle.Bold))
        using (var ink = new SolidBrush(Color.FromArgb(25, 43, 72)))
        using (var muted = new SolidBrush(Color.FromArgb(99, 116, 144)))
        using (var blue = new SolidBrush(Color.FromArgb(54, 102, 226)))
        using (var teal = new SolidBrush(Color.FromArgb(10, 137, 112)))
        using (var light = new SolidBrush(Color.FromArgb(242, 246, 253)))
        using (var grid = new Pen(Color.FromArgb(225, 232, 245)))
        using (var line = new Pen(blue, 3))
        {
            g.Clear(Color.FromArgb(228, 234, 245));
            g.TranslateTransform(x, y);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.FillRectangle(Brushes.White, 0, 0, 650, 330);
            g.DrawString("项目周报", title, ink, 25, 19);
            g.DrawString("12 月 07 日   –   12 月 13 日", label, muted, 458, 26);
            g.FillRectangle(light, 28, 64, 594, 86);
            string[] names = { "完成任务", "按时交付率", "本周活跃成员" };
            string[] values = { "128", "96.4%", "24" };
            for (int i = 0; i < 3; i++)
            {
                g.DrawString(names[i], label, muted, 48 + i * 197, 78);
                g.DrawString(values[i], number, ink, 45 + i * 197, 98);
                if (i < 2) g.DrawLine(grid, 225 + i * 197, 82, 225 + i * 197, 132);
            }
            g.DrawString("+18%", label, teal, 116, 113);
            g.DrawString("+3.5%", label, teal, 342, 113);
            g.DrawString("每日完成量", label, ink, 26, 169);
            string[] days = { "周一", "周二", "周三", "周四", "周五", "周六", "周日" };
            var points = new Point[7];
            int[] series = { 265, 243, 254, 225, 232, 201, 211 };
            for (int i = 0; i < 4; i++) g.DrawLine(grid, 29, 204 + i * 26, 619, 204 + i * 26);
            for (int i = 0; i < 7; i++)
            {
                points[i] = new Point(48 + i * 92, series[i]);
                g.DrawString(days[i], label, muted, points[i].X - 15, 292);
            }
            g.DrawLines(line, points);
            foreach (Point p in points)
            {
                g.FillEllipse(Brushes.White, p.X - 4, p.Y - 4, 8, 8);
                g.DrawEllipse(line, p.X - 4, p.Y - 4, 8, 8);
            }
        }
        return b;
    }

    static void Preview(string dir)
    {
        Directory.CreateDirectory(dir);
        var settings = Activator.CreateInstance(T("AppSettings"));
        Set(settings, "SaveDir", @"D:\Pictures\SnapPin");
        T("AppSettings").GetField("Current").SetValue(null, settings);
        using (var f = (Form)Activator.CreateInstance(T("SettingsForm")))
            for (int i = 0; i < 5; i++) Render(f, Path.Combine(dir, "settings"+i), () => Call(f, "SetPage", i));
        using (var f = Overlay(Sample(1024, 560, 70, 72)))
        {
            Set(f, "_editing", true);
            Set(f, "_sel", new Rectangle(70, 72, 650, 330));
            foreach (string n in new[] {"_base", "_work"})
            {
                ((Bitmap)Field(f, n)).Dispose();
                Set(f, n, Sample(650,330,0,0));
            }
            Call(f,"BuildToolbar");
            Call(f,"BuildLayerPanel");
            Set(f,"_cursor",new Point(-1,-1));
            var sample = (Bitmap)Field(f, "_work");
            Set(f,"_tool",Enum.Parse(T("EditorTool"),"Rect"));
            Call(f,"PushWorkUndo");
            using (var g = Graphics.FromImage(sample))
            using (var pen = new Pen((Color)Field(f,"_ink"), 3))
                g.DrawRectangle(pen, 235, 71, 168, 71);
            Call(f,"EndAnnotationAction");
            Set(f,"_tool",Enum.Parse(T("EditorTool"),"Arrow"));
            Call(f,"PushWorkUndo");
            using (var g = Graphics.FromImage(sample))
            using (var pen = new Pen((Color)Field(f,"_ink"), 3))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Call(f, "DrawArrowShape", g, pen, new Point(442, 250), new Point(499, 208));
            }
            Call(f,"EndAnnotationAction");
            Set(f,"_selectedLayer",null);
            Render(f, Path.Combine(dir,"edit"), () => {
                Set(f,"_tool",Enum.Parse(T("EditorTool"),"Rect"));
                Call(f,"UpdateToolButtons"); Call(f,"ShowOptionsForTool");
                Call(f,"PositionToolbar"); Call(f,"RefreshLayerPanel");
                ((Control)Field(f,"_layerPanel")).Visible = true;
                ((Control)Field(f,"_toolbar")).Visible = true;
            });
            Call(f, "OnToolbarCommand", 4);
            Call(Field(Field(f, "_optionsBar"), "MarkerOpacity"), "SetPercent", 45);
            Call(f, "SetToolInk", Enum.Parse(T("EditorTool"), "Highlight"), Color.FromArgb(255, 204, 30));
            Set(f, "_width", 5);
            Call(f, "PushWorkUndo");
            Call(f, "DrawHighlight", new Point(50, 118), new Point(149, 118));
            Call(f, "CommitMarkerLayer");
            Call(f, "EndAnnotationAction");
            object layer = Field(f, "_selectedLayer");
            object draft = Call(f, "GetLayerProperties", layer);
            Set(f, "_selectedLayer", null);
            Render(f, Path.Combine(dir, "marker"), () => {
                Call(f, "UpdateToolButtons"); Call(f, "ShowOptionsForTool");
                Call(f, "PositionToolbar"); Call(f, "RefreshLayerPanel");
            });
            using (var panel = (Form)Activator.CreateInstance(T("LayerPropertiesDialog"), draft))
                Render(panel, Path.Combine(dir, "layer"));
            Set(draft, "Name", "标题");
            Set(draft, "Ink", Color.RoyalBlue);
            Set(draft, "Text", "每周进度");
            Set(draft, "Family", "Microsoft YaHei UI");
            Set(draft, "FontSize", 20f);
            Set(draft, "Alpha", 210);
            using (var panel = (Form)Activator.CreateInstance(T("LayerPropertiesDialog"), draft))
                Render(panel, Path.Combine(dir, "text"));
        }
        using (var f = (Form)Activator.CreateInstance(T("EditorForm"), Sample(800, 2800, 75, 50)))
        {
            f.ClientSize = new Size(960, 590);
            Render(f, Path.Combine(dir,"long"), () => {Call(f, "FitToWindow"); Call(f, "ShowOptionsForTool");});
        }
        using (var f = (Form)Activator.CreateInstance(T("ScrollCaptureBar"), new Rectangle(0,0,780,480)))
            Render(f, Path.Combine(dir,"scroll"));
    }
}
