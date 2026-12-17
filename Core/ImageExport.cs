using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace SnapPin
{
    internal static class ImageExport
    {
        // 同秒连拍和临时文件并发写入都不能覆盖已有文件。
        public static string SaveNew(Bitmap image, string directory, DateTime now)
        {
            Directory.CreateDirectory(directory);
            string stem = "SnapPin_" + now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            for (int i = 0; ; i++)
            {
                string path = Path.Combine(directory, stem + (i == 0 ? "" : "_" + i) + ".png");
                FileStream file;
                try { file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
                catch (IOException ex) when ((ex.HResult & 0xffff) == 80 || (ex.HResult & 0xffff) == 183)
                {
                    continue;
                }
                try
                {
                    using (file) image.Save(file, ImageFormat.Png);
                    return path;
                }
                catch
                {
                    TryDelete(path);
                    throw;
                }
            }
        }

        public static void CopyFile(Bitmap image)
        {
            string file = SaveNew(image, Path.Combine(Path.GetTempPath(), "SnapPin"), DateTime.Now);
            try
            {
                var data = new DataObject();
                data.SetData(DataFormats.FileDrop, new[] { file });
                data.SetData(DataFormats.Bitmap, true, image);
                // copy=true 在返回前刷新剪贴板，此后调用方可释放原图。
                Clipboard.SetDataObject(data, true);
            }
            catch
            {
                TryDelete(file);
                throw;
            }
        }

        private static void TryDelete(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
