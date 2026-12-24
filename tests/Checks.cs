using System;
using System.Collections;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// 同一个独立测试进程可装载 2.4.5 或优化版，无需启动托盘、覆盖设置或读取桌面像素。
internal static partial class Checks
{
    static Assembly app;
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static Type T(string name) => app.GetType("SnapPin." + name, true);
    static object Field(object o, string name) => o.GetType().GetField(name, Flags).GetValue(o);
    static void Set(object o, string name, object value) => o.GetType().GetField(name, Flags).SetValue(o, value);
    static object Call(object o, string name, params object[] args) =>
        o.GetType().GetMethod(name, Flags).Invoke(o, args);
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            app = Assembly.LoadFrom(Path.GetFullPath(args[0]));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var timer = Stopwatch.StartNew();
            switch (args[1])
            {
                case "overlay": Paint(true, 1920, 1080); break;
                case "long": Paint(false, 960, 5400); break;
                case "scroll": Stitch(false, 1024, 600, 240, 32); break;
                case "ocr": CheckOcr(args.Length > 2 ? args[2] : null); break;
                case "video": CheckVideo(args[2]); break;
                case "layout": OcrLayout(args[2]); break;
                case "quality": OcrQuality(args.Length > 2 ? args[2] : "zh-Hans-CN"); break;
                case "test": Regression(); break;
                case "preview": Preview(args[2]); break;
                default: throw new ArgumentException(args[1]);
            }
            timer.Stop();
            var p = Process.GetCurrentProcess();
            Console.WriteLine("{0},{1:F2},{2:F2},{3:F2},{4},{5}", args[1],
                p.PeakWorkingSet64 / 1048576d, p.WorkingSet64 / 1048576d,
                p.PrivateMemorySize64 / 1048576d, timer.ElapsedMilliseconds, p.TotalProcessorTime.TotalMilliseconds);
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    static Bitmap Blank(int w, int h)
    {
        var b = new Bitmap(w, h);
        using (var g = Graphics.FromImage(b)) g.Clear(Color.White);
        return b;
    }

    static Form Overlay(Bitmap b)
    {
        var rect = new Rectangle(Point.Empty, b.Size);
        var form = (Form)Activator.CreateInstance(T("CaptureOverlay"), b, rect,
            Enum.Parse(T("CaptureMode"), "Rect"));
        Set(form, "_sel", rect);
        // 不显示窗体，不启动编辑器的全局键盘钩子。
        Set(form, "_work", b.Clone(rect, PixelFormat.Format32bppArgb));
        if (form.GetType().GetField("_base", Flags) != null)
            Set(form, "_base", b.Clone(rect, PixelFormat.Format32bppArgb));
        Call(form, "EnsureActiveGroup");
        Set(form, "_tool", Enum.Parse(T("EditorTool"), "Pen"));
        return form;
    }

    static void Paint(bool overlay, int w, int h)
    {
        var b = Blank(w, h);
        using (var f = overlay ? Overlay(b) : (Form)Activator.CreateInstance(T("EditorForm"), b))
        {
            Set(f, "_tool", Enum.Parse(T("EditorTool"), "Pen"));
            string bmp = overlay ? "_work" : "_bmp";
            for (int i = 0; i < 12; i++)
            {
                int y = i * (h / 13) + 10;
                Call(f, overlay ? "PushWorkUndo" : "PushUndo");
                Call(f, "DrawPen", new Point(20, y), new Point(280, y + 20));
                if (overlay) Call(f, "EndAnnotationAction");
                Check(((Bitmap)Field(f, bmp)).GetPixel(150, y + 10).ToArgb() != -1, "stroke");
            }
            for (int i = 11; i >= 0; i--)
            {
                Call(f, overlay ? "UndoWork" : "Undo");
                Check(((Bitmap)Field(f, bmp)).GetPixel(150, i * (h / 13) + 20).ToArgb() == -1, "undo");
            }
            for (int i = 0; i < 12; i++)
            {
                Call(f, overlay ? "RedoWork" : "Redo");
                Check(((Bitmap)Field(f, bmp)).GetPixel(150, i * (h / 13) + 20).ToArgb() != -1, "redo");
            }
        }
    }

    // 行号确定 RGB。帧间有严格的重叠，毋须生成第二张完整的参考长图。
    static Bitmap Frame(int width, int height, int start)
    {
        var b = new Bitmap(width, height);
        var bits = b.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, b.PixelFormat);
        try
        {
            var row = new int[width];
            for (int y = 0; y < height; y++)
            {
                Fill(row, start + y);
                Marshal.Copy(row, 0, IntPtr.Add(bits.Scan0, bits.Stride * y), width);
            }
        }
        finally { b.UnlockBits(bits); }
        return b;
    }

    static void Fill(int[] row, int y)
    {
        int hash = unchecked(y * 1664525 + 1013904223);
        for (int x = 0; x < row.Length; x++)
        {
            hash = unchecked(hash * 1664525 + 1013904223);
            row[x] = (int)((uint)hash >> 8) | -16777216;
        }
    }

    static void Stitch(bool up, int w, int h, int delta, int count, bool noise = false)
    {
        Bitmap result = null;
        Type session = app.GetType("SnapPin.StitchSession");
        using (var s = session == null ? null : (IDisposable)Activator.CreateInstance(session, new object[] { up }))
        {
            for (int i = 0; i < count; i++)
            {
                int offset = (up ? count - 1 - i : i) * delta;
                using (var frame = Frame(w, h, offset))
                {
                    // 只污染与上一帧重叠的像素，正确的拼接应完整保留原图。
                    if (noise && i > 0) frame.SetPixel(2, up ? delta : 0, Color.Magenta);
                    if (s != null)
                    {
                        Check((bool)Call(s, "TryAdd", frame), "append " + i);
                        if (i == 0) Check(!(bool)Call(s, "TryAdd", frame), "same");
                    }
                    else if (i == 0) result = (Bitmap)frame.Clone();
                    else
                    {
                        var engine = T("StitchEngine");
                        object match = engine.GetMethod(up ? "AnalyzeUp" : "Analyze")
                            .Invoke(null, new object[] { result, frame });
                        Check((bool)Field(match, "HasNewContent") && (int)Field(match, "Overlap") == h - delta, "overlap");
                        var merged = (Bitmap)engine.GetMethod(up ? "AppendUp" : "Append")
                            .Invoke(null, new object[] { result, frame, h - delta });
                        result.Dispose();
                        result = merged;
                    }
                }
            }
            if (s != null) result = (Bitmap)Call(s, "Finish");
        }
        using (result)
        {
            Check(result.Width == w && result.Height == h + delta * (count - 1), "size");
            var row = new int[w];
            var actual = new int[w];
            var data = result.LockBits(new Rectangle(Point.Empty, result.Size), ImageLockMode.ReadOnly, result.PixelFormat);
            try
            {
                for (int y = 0; y < data.Height; y++)
                {
                    Fill(row, y);
                    Marshal.Copy(IntPtr.Add(data.Scan0, data.Stride * y), actual, 0, w);
                    for (int x = 0; x < w; x++)
                        if (row[x] != actual[x]) throw new Exception("stitch pixel " + x + "," + y);
                }
            }
            finally { result.UnlockBits(data); }
        }
    }

    static void Regression()
    {
        Paint(true, 401, 411);
        Paint(false, 401, 411);
        Stitch(true, 137, 140, 48, 8);
        Stitch(false, 137, 140, 48, 8);
        if (app.GetType("SnapPin.StitchSession") != null)
        {
            Stitch(false, 251, 175, 57, 9);
            Stitch(true, 251, 175, 57, 9);
            Stitch(false, 251, 175, 57, 9, true);
            Stitch(true, 251, 175, 57, 9, true);
            LongBrush();
            Interaction();
            LayerHistory();
            LayerPropertiesAndInk();
            Export();
            Utilities();
        }
    }
}
