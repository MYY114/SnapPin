using System;
using System.Collections;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static partial class Checks
{
    static int[] Pixels(Bitmap b)
    {
        var buffer = new int[b.Width * b.Height];
        var data = b.LockBits(new Rectangle(Point.Empty, b.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < data.Height; y++)
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), buffer, data.Width * y, data.Width);
        }
        finally { b.UnlockBits(data); }
        return buffer;
    }

    static void Equal(int[] expected, Bitmap b, string name)
    {
        int[] actual = Pixels(b);
        Check(actual.Length == expected.Length, name + " dimensions");
        for (int i = 0; i < expected.Length; i++)
            if (actual[i] != expected[i]) throw new Exception(name + " @" + i);
    }

    static void LongBrush()
    {
        using (var editor = (Form)Activator.CreateInstance(T("EditorForm"), Frame(259, 197, 0)))
        {
            var initial = Pixels((Bitmap)Field(editor, "_bmp"));
            foreach (string tool in new[] { "Pen", "Highlight", "Mosaic", "Eraser" })
            {
                Set(editor, "_tool", Enum.Parse(T("EditorTool"), tool));
                var before = Pixels((Bitmap)Field(editor, "_bmp"));
                Call(editor, "PushUndo");
                for (int x = 0; x <= 258; x += 3)
                {
                    var a = new Point(x, x % 197);
                    var b = new Point(258 - x, 196 - x % 197);
                    if (tool == "Mosaic") Call(editor, "PixelateAt", a);
                    else Call(editor, tool == "Eraser" ? "EraseAt" : "Draw" + tool, a, b);
                }
                var after = Pixels((Bitmap)Field(editor, "_bmp"));
                Call(editor, "Undo");
                Equal(before, (Bitmap)Field(editor, "_bmp"), "undo " + tool);
                Call(editor, "Redo");
                Equal(after, (Bitmap)Field(editor, "_bmp"), "redo " + tool);
            }
            Call(editor, "PushUndo");
            Set(editor, "_eraseRect", new Rectangle(0, 0, 259, 197));
            Call(editor, "CommitEraserBox");
            Equal(initial, (Bitmap)Field(editor, "_bmp"), "eraser original");
            Call(editor, "Undo");
            Call(editor, "PushUndo");
            Call(editor, "EraseAt", new Point(0, 0), new Point(10, 10));
            var branch = Pixels((Bitmap)Field(editor, "_bmp"));
            Call(editor, "Redo");
            Equal(branch, (Bitmap)Field(editor, "_bmp"), "redo invalidation");
        }
    }

    static bool Recolor(Form f, Color c)
    {
        object layer = Field(f, "_selectedLayer");
        object draft = Call(f, "GetLayerProperties", layer);
        Set(draft, "Ink", c);
        return (bool)Call(f, "ApplyLayerProperties", layer, draft);
    }

    static void LayerPropertiesAndInk()
    {
        using (var f = Overlay(Blank(704, 320)))
        {
            Call(f, "BuildToolbar");
            Call(f, "BuildLayerPanel");
            Set(f, "_editing", true);
            var bar = (Control)Field(f, "_toolbar");
            var marker = (Rectangle)Call(bar, "ButtonRect", 4);
            var tap = new MouseEventArgs(MouseButtons.Left, 1, marker.Right - 5, marker.Top + 4, 0);
            Call(bar, "OnMouseDown", tap);
            Call(bar, "OnMouseUp", tap);
            Check(Field(f, "_tool").ToString() == "Highlight", "old dot now activates highlighter");
            var opacity = Field(Field(f, "_optionsBar"), "MarkerOpacity");
            Check((int)Field(f, "_markerAlpha") == 80, "original marker default");
            Call(opacity, "SetPercent", 50);
            Check((int)Field(f, "_markerAlpha") == 128, "slider updates marker");
            Set(f, "_ink", Color.Blue);
            Call(f, "PushWorkUndo");
            Call(f, "DrawHighlight", new Point(22, 53), new Point(190, 53));
            Call(f, "DrawHighlight", new Point(186, 53), new Point(60, 53));
            Call(f, "CommitMarkerLayer");
            Call(f, "EndAnnotationAction");
            var layers = (IList)Field(f, "_layers");
            Check(layers.Count == 1 && (int)Field(layers[0], "Alpha") == 128, "marker property");
            var b = (Bitmap)Field(f, "_work");
            var before = Pixels(b);
            Check(Math.Abs(b.GetPixel(90, 53).R - 127) <= 1, "marker same stroke no stacking");
            Call(f, "RebuildWorkFromLayers");
            Equal(before, b, "marker rebuild");
            object originalContent = Field(layers[0], "Content");
            Call(f, "EnterEyedropper");
            Call(f, "PickEyedropperColor", new Point(5, 5));
            Check(((Color)Field(f, "_ink")).ToArgb() == -1, "V sets tool color");
            Check(((Color)Field(layers[0], "InkColor")).ToArgb() == Color.Blue.ToArgb(), "V preserves layer");
            Equal(before, b, "V preserves pixels");
            Call(f, "EnterCursorMode");
            Call(f, "EnterEyedropper");
            Call(f, "PickEyedropperColor", new Point(90, 53));
            Call(f, "OnToolbarCommand", 3);
            Check(((Color)Field(f, "_ink")).ToArgb() == b.GetPixel(90, 53).ToArgb(), "V sets next tool from cursor");
            Equal(before, b, "cursor V preserves pixels");
            object v = Call(f, "GetLayerProperties", layers[0]);
            Check(!(bool)Call(f, "ApplyLayerProperties", layers[0], v), "no-op edit");
            Set(v, "Alpha", 255);
            Check((bool)Call(f, "ApplyLayerProperties", layers[0], v), "opacity applied");
            Check(ReferenceEquals(originalContent, Field(layers[0], "Content")), "opacity shares bitmap");
            Check(b.GetPixel(90, 53).R == 0, "reversible alpha");
            Set(v, "Name", "highlighter");
            Set(v, "Angle", 12f);
            Set(v, "Size", new Size(215, 36));
            Set(v, "Ink", Color.Lime);
            Check((bool)Call(f, "ApplyLayerProperties", layers[0], v), "edit several fields");
            var after = Pixels(b);
            Call(f, "UndoWork");
            Check((float)Field(layers[0], "Angle") == 0 && b.GetPixel(90, 53).B == 255, "one undo for edit");
            Call(f, "UndoWork");
            Call(f, "RebuildWorkFromLayers");
            Equal(before, b, "opacity undo");
            Call(f, "UndoWork");
            Check(layers.Count == 0, "V creates no history");
            for (int i = 0; i < 3; i++) Call(f, "RedoWork");
            Call(f, "RebuildWorkFromLayers");
            Equal(after, b, "property redo");
            Check((string)Field(layers[0], "Name") == "highlighter", "name redo");
            Set(layers[0], "Locked", true);
            Set(v, "Alpha", 0);
            Check(!(bool)Call(f, "ApplyLayerProperties", layers[0], v), "locked layer");
            Set(layers[0], "Locked", false);
            Set(Field(layers[0], "Group"), "Locked", true);
            Check(!(bool)Call(f, "ApplyLayerProperties", layers[0], v), "locked parent");
            Set(Field(layers[0], "Group"), "Locked", false);
            Check((bool)Call(f, "ApplyLayerProperties", layers[0], v), "zero opacity");
            Check(b.GetPixel(90, 53).ToArgb() == -1, "fully transparent");
            Call(f, "DuplicateSelectedItem");
            Check((int)Field(layers[1], "Alpha") == 0, "duplicate alpha");
            Call(f, "DuplicateGroup", Field(layers[0], "Group"));
            Check((int)Field(layers[2], "Alpha") == 0, "duplicate group alpha");
        }
        using (var editor = (Form)Activator.CreateInstance(T("EditorForm"), Blank(288, 170)))
        {
            Call(editor, "SetTool", Enum.Parse(T("EditorTool"), "Highlight"));
            Call(Field(Field(editor, "_options"), "MarkerOpacity"), "SetPercent", 20);
            Set(editor, "_ink", Color.Red);
            Call(editor, "PushUndo");
            Call(editor, "DrawHighlight", new Point(10, 80), new Point(150, 80));
            var b = (Bitmap)Field(editor, "_bmp");
            Check(Math.Abs(b.GetPixel(70, 80).G - 204) <= 1, "long marker opacity");
            Call(editor, "Undo");
            Check(b.GetPixel(70, 80).ToArgb() == -1, "long marker undo");
            Set(editor, "_markerBrushMode", true);
            var o = (Point)Call(editor, "Origin");
            var canvas = Field(editor, "_canvas");
            Action<string, int> mouse = (action, x) => Call(editor, "CanvasMouse" + action, canvas,
                new MouseEventArgs(MouseButtons.Left, 1, o.X + x, o.Y + 80, 0));
            mouse("Down", 10);
            for (int x = 11; x < 151; x++) mouse("Move", x);
            mouse("Up", 151);
            Check(Math.Abs(b.GetPixel(70, 80).G - 204) <= 1, "continuous marker opacity");
            var pixels = Pixels(b);
            Call(editor, "SetPickingInk", true);
            mouse("Down", 70);
            mouse("Up", 70);
            Check(((Color)Field(editor, "_ink")).ToArgb() == b.GetPixel(70, 80).ToArgb(), "long eyedropper");
            Equal(pixels, b, "long pick preserves pixels");
            Call(editor, "Undo");
            Check(b.GetPixel(70, 80).ToArgb() == -1, "long brush undo");
        }
    }

    static void LayerHistory()
    {
        using (var f = Overlay(Blank(420, 310)))
        {
            Call(f, "BuildToolbar");
            Call(f, "BuildLayerPanel");
            Call(f, "PushWorkUndo");
            Call(f, "DrawPen", new Point(18, 22), new Point(110, 55));
            Call(f, "EndAnnotationAction");
            Call(f, "DuplicateSelectedItem");
            var two = Pixels((Bitmap)Field(f, "_work"));
            Check((bool)Recolor(f, Color.Black), "recolor");
            Call(f, "UndoWork");
            Equal(two, (Bitmap)Field(f, "_work"), "duplicate colors");
            Call(f, "RedoWork");
            Call(f, "UndoWork");
            var layers = (IList)Field(f, "_layers");
            Check(layers.Count == 2, "duplicate layers");
            object layer = layers[0];
            Set(layer, "Tool", Enum.Parse(T("EditorTool"), "Text"));
            Call(f, "PushLayerUndo");
            Call(f, "RenderTextLayer", layer, "Test", "Arial", 16f, false, false, false, false, Color.Red);
            var first = Pixels((Bitmap)Field(f, "_work"));
            Call(f, "PushLayerUndo");
            Call(f, "RenderTextLayer", layer, "New", "Arial", 22f, true, false, true, false, Color.Blue);
            var second = Pixels((Bitmap)Field(f, "_work"));
            var draft = Call(f, "GetLayerProperties", layer);
            using (var dialog = (Form)Activator.CreateInstance(T("LayerPropertiesDialog"), draft))
            {
                IntPtr handle = dialog.Handle;
                Check(((ComboBox)Field(dialog, "_family")).Text == "Arial", "font selection");
                ((TextBox)Field(dialog, "_hex")).Text = "#1020AF";
                Call(Field(dialog, "_opacity"), "SetPercent", 33);
                Call(dialog, "Apply");
                Check((int)Field(draft, "Alpha") == 84 && ((Color)Field(draft, "Ink")).B == 175, "text dialog color & alpha");
                Equal(second, (Bitmap)Field(f, "_work"), "draft isolation");
            }
            Call(f, "UndoWork");
            Call(f, "RebuildWorkFromLayers");
            Equal(first, (Bitmap)Field(f, "_work"), "text undo and composite");
            Call(f, "RedoWork");
            Call(f, "RebuildWorkFromLayers");
            Equal(second, (Bitmap)Field(f, "_work"), "text redo and composite");
            for (int i = 0; i < 20; i++)
            {
                Set(f, "_selectedLayer", layers[0]);
                Recolor(f, i % 2 == 0 ? Color.Red : Color.Blue);
            }
            for (int i = 0; i < 12; i++) Call(f, "UndoWork");
            var oldest = Pixels((Bitmap)Field(f, "_work"));
            Call(f, "UndoWork");
            Equal(oldest, (Bitmap)Field(f, "_work"), "history bound");
            Call(f, "DeleteLayer", layers[0]);
            Check(layers.Count == 1, "delete");
            Call(f, "UndoWork");
            Check(layers.Count == 2, "restore deleted");
            Call(f, "ClearEditHistory");
            Call(f, "RebuildWorkFromLayers");
            Call(f, "ExitEditMode");
            Check(((ICollection)Field(f, "_layers")).Count == 0, "exit cleanup");
        }
    }

    static void Export()
    {
        string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        try
        {
            var save = T("ImageExport").GetMethod("SaveNew");
            var time = new DateTime(2026, 4, 5, 12, 34, 56);
            using (var b = Blank(19, 12))
            {
                string a = (string)save.Invoke(null, new object[] { b, dir, time });
                b.SetPixel(5, 2, Color.Black);
                string c = (string)save.Invoke(null, new object[] { b, dir, time });
                Check(a != c, "unique path");
                using (var original = new Bitmap(a)) Check(original.GetPixel(5, 2).ToArgb() == -1, "no overwrite");
                using (var copy = new Bitmap(c)) Equal(Pixels(b), copy, "saved png");
            }
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    static void Interaction()
    {
        using (var f = (Form)Activator.CreateInstance(T("EditorForm"), Blank(320, 280)))
        {
            var bar = (Control)Field(f, "_bar");
            for (int i = 0; i < 17; i++)
            {
                Rectangle area = (Rectangle)Call(bar, "ButtonRect", i);
                var center = new Point(area.X + area.Width / 2, area.Y + area.Height / 2);
                Check(bar.ClientRectangle.Contains(area) && (int)Call(bar, "HitButton", center) == i, "toolbar " + i);
            }
            Call(f, "SetTool", Enum.Parse(T("EditorTool"), "Pen"));
            Set(f, "_penLineMode", true);
            Call(f, "SetScale", 1.0, null);
            var o = (Point)Call(f, "Origin");
            Action<string, int, int, MouseButtons> mouse = (action, x, y, button) =>
                Call(f, "CanvasMouse" + action, Field(f, "_canvas"), new MouseEventArgs(button, 1, x + o.X, y + o.Y, 0));
            Action<int, int> click = (x, y) =>
            {
                mouse("Down", x, y, MouseButtons.Left);
                mouse("Up", x, y, MouseButtons.Left);
            };
            var initial = Pixels((Bitmap)Field(f, "_bmp"));
            click(25, 40);
            mouse("Move", 180, 40, MouseButtons.None);
            Equal(initial, (Bitmap)Field(f, "_bmp"), "non-destructive line preview");
            click(180, 40);
            Check(((Bitmap)Field(f, "_bmp")).GetPixel(100, 40).ToArgb() != -1, "anchor line");
            mouse("Down", 180, 40, MouseButtons.Right);
            Check(Field(f, "_lineAnchor") == null, "right click finishes");
            Call(f, "Undo");
            Equal(initial, (Bitmap)Field(f, "_bmp"), "line undo");
            Call(f, "SetTool", Enum.Parse(T("EditorTool"), "Highlight"));
            mouse("Down", 10, 80, MouseButtons.Left);
            mouse("Move", 90, 120, MouseButtons.Left);
            mouse("Up", 190, 80, MouseButtons.Left);
            var marker = (Bitmap)Field(f, "_bmp");
            Check(marker.GetPixel(100, 80).ToArgb() != -1 && marker.GetPixel(90, 120).ToArgb() == -1, "drag straight");
            Check(Field(f, "_lineAnchor") == null, "release finishes");
            Call(f, "Undo");
            Equal(initial, marker, "marker undo");
            Call(f, "OnKeyDown", new KeyEventArgs(Keys.Control | Keys.Add));
            Check((double)Field(f, "_scale") > 1, "zoom in");
            Call(f, "OnKeyDown", new KeyEventArgs(Keys.Control | Keys.D1));
            Check((double)Field(f, "_scale") == 1, "actual pixels");
        }
        using (var settings = (Form)Activator.CreateInstance(T("SettingsForm")))
        {
            Call(settings, "ProcessCmdKey", new Message(), Keys.Control | Keys.Tab);
            Check((int)Field(settings, "_pageIndex") == 1, "next page");
            Check(!(bool)Call(settings, "TryRecordHotkey", (int)Keys.F1, 0u), "inactive settings ignore keys");
            var box = (TextBox)Field(settings, "_captureBox");
            Call(settings, "HotkeyBoxKeyDown", box, new KeyEventArgs(Keys.Control | Keys.Shift | Keys.F8));
            Check(box.Text == "Ctrl+Shift+F8", "record chord");
            Call(settings, "HotkeyBoxKeyDown", box, new KeyEventArgs(Keys.Back));
            Check(box.Text.Length == 0, "clear chord");
            Call(settings, "ProcessCmdKey", new Message(), Keys.Control | Keys.Shift | Keys.Tab);
            Check((int)Field(settings, "_pageIndex") == 0, "previous page");
        }
    }

    static void Utilities()
    {
        using (var f = (Form)Activator.CreateInstance(T("SettingsForm")))
        {
            for (int i = 0; i < 5; i++) Call(f, "SetPage", i);
            Check(f.CancelButton != null, "settings escape");
        }
        using (var pin = (Form)Activator.CreateInstance(T("PinForm"), Frame(80, 60, 3)))
        {
            Call(pin, "RotateBitmap", RotateFlipType.Rotate90FlipNone);
            Check(((Bitmap)Field(pin, "_bmp")).Size == new Size(60, 80), "rotate");
            Call(pin, "SetClickThrough", true);
            Call(pin, "SetClickThrough", false);
        }
        using (var b = Frame(31, 36, 4))
        {
            using (var picker = (Form)Activator.CreateInstance(T("ColorPickerForm"), b, new Rectangle(-10, -20, 31, 36), false))
                Check(((Color)Call(picker, "Sample", new Point(50, -1))).ToArgb() == b.GetPixel(30, 0).ToArgb(), "clamp");
            Check(b.Width == 31, "borrowed image");
            using (var target = Blank(460, 380))
            using (var g = Graphics.FromImage(target))
            {
                var draw = T("ColorLoupe").GetMethod("Draw");
                draw.Invoke(null, new object[] {g, b, new Point(-10, -20), new Point(-10, -20),
                    Point.Empty, target.Size, false, Rectangle.Empty});
                Check(target.GetPixel(28, 28).ToArgb() == Color.Black.ToArgb(), "loupe pad");
                Check(target.GetPixel(22 + 9 * 11 + 5, 22 + 9 * 11 + 5).ToArgb() == b.GetPixel(2, 2).ToArgb(), "loupe grid");
            }
        }
        using (var bar = (Form)Activator.CreateInstance(T("ScrollCaptureBar"), new Rectangle(0, 0, 120, 130)))
            Check(bar.Region != null, "scroll region");
        foreach (var key in new[] { "", "F1", "Ctrl+Shift+T", "Ctrl+Alt+S", "Win+F24", "V" })
        {
            object def = T("HotkeyDef").GetMethod("Parse").Invoke(null, new object[] { key });
            var formatted = T("HotkeyDef").GetMethod("Format").Invoke(null, new[] { Field(def, "Key"), Field(def, "Mods") });
            Check(key == (string)formatted, "hotkey " + key);
        }
    }
}
