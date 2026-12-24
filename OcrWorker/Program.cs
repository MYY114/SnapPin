using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace SnapPin.Ocr
{
    internal static class Program
    {
        // No files, clipboard access or network. One process per screenshot, one tile at a time.
        private static int Main(string[] args)
        {
            if (args.Length != 1 || args[0] != "--ocr-worker") return 2;
            try
            {
                using (var reader = new BinaryReader(Console.OpenStandardInput()))
                using (var writer = new BinaryWriter(Console.OpenStandardOutput()))
                {
                    if (reader.ReadString() != "zh-Hans-CN") return 2;
                    using (var engine = new Recognizer(AppDomain.CurrentDomain.BaseDirectory))
                    {
                        writer.Write("pp-ocr-v4");
                        writer.Flush();
                        byte[] pixels = null;
                        while (true)
                        {
                            int width = reader.ReadInt32();
                            if (width == 0) return 0;
                            int height = reader.ReadInt32();
                            if (width < 1 || height < 1 || width > 4096 || height > 2048 ||
                                (long)width * height > 4500000) return 2;
                            int size = width * height * 4;
                            if (pixels == null || pixels.Length < size) pixels = new byte[size];
                            int pos = 0;
                            while (pos < size)
                            {
                                int read = reader.Read(pixels, pos, size-pos);
                                if (read == 0) return 1;
                                pos += read;
                            }
                            var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                            try
                            {
                                // Screen capture uses BGRA. Its alpha channel can be zero.
                                using (var image = new Bitmap(width, height, width * 4, PixelFormat.Format32bppRgb, pin.AddrOfPinnedObject()))
                                {
                                    var layout = new TextLayout(pixels,width,height);
                                    var boxes = engine.Locate(image,layout);
                                    writer.Write(boxes.Count);
                                    writer.Flush();
                                    foreach (Rectangle box in boxes)
                                    {
                                        var line = engine.ReadLine(image,box);
                                        layout.RestoreSpaces(line,box);
                                        writer.Write(line.Count);
                                        foreach (var glyph in line)
                                        {
                                            writer.Write(glyph.Text);
                                            writer.Write(glyph.Box.X);
                                            writer.Write(glyph.Box.Y);
                                            writer.Write(glyph.Box.Width);
                                            writer.Write(glyph.Box.Height);
                                        }
                                        writer.Flush();
                                    }
                                }
                            }
                            finally { pin.Free(); }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                using (var error = new StreamWriter(Console.OpenStandardError(), new System.Text.UTF8Encoding(false)))
                    error.WriteLine(ex.GetBaseException().Message);
                return 1;
            }
        }
    }

    internal sealed class Glyph
    {
        public string Text;
        public int Step;
        public RectangleF Box;
    }
}
