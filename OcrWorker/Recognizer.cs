using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;

namespace SnapPin.Ocr
{
    internal sealed class Recognizer : IDisposable
    {
        private InferenceSession detector;
        private readonly InferenceSession reader;
        private readonly string detectorFile;
        private readonly RunOptions run = new RunOptions();
        private readonly string[] alphabet;

        internal Recognizer(string root)
        {
            detectorFile = Path.Combine(root,"ch_PP-OCRv4_det_infer.onnx");
            using (var options = Options())
            {
                reader = new InferenceSession(Path.Combine(root,"ch_PP-OCRv4_rec_infer.onnx"), options);
                string keys = reader.ModelMetadata.CustomMetadataMap["character"].TrimEnd('\r','\n').Replace("\r","");
                alphabet = ("\n" + keys + "\n ").Split('\n');
            }
        }

        private static SessionOptions Options()
        {
            var options = new SessionOptions
            {
                IntraOpNumThreads = 2, InterOpNumThreads = 1,
                EnableCpuMemArena = false, EnableMemoryPattern = false,
                ExecutionMode = ExecutionMode.ORT_SEQUENTIAL
            };
            options.AddSessionConfigEntry("session.intra_op.allow_spinning","0");
            return options;
        }

        public void Dispose()
        {
            detector?.Dispose();
            reader.Dispose();
            run.Dispose();
        }

        private static int RoundUp(int n) => (n + 31) & ~31;

        internal List<Rectangle> Locate(Bitmap image, TextLayout layout) =>
            layout.PlainRows() ?? Detect(image);

        // Convert only the required rectangle. PP-OCRv4 expects planar BGR, range [-1,1].
        private static OrtValue Input(Bitmap image, Rectangle source, int width, int height, int stride, int rows, int pad)
        {
            var data = new float[3 * rows * stride];
            using (var scaled = new Bitmap(width,height,PixelFormat.Format32bppRgb))
            {
                using (var g=Graphics.FromImage(scaled))
                using (var attr = new ImageAttributes())
                {
                    g.InterpolationMode = InterpolationMode.Bilinear;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    attr.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(image,new Rectangle(0,0,width,height),source.X,source.Y,source.Width,source.Height,GraphicsUnit.Pixel,attr);
                }
                var bits = scaled.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadOnly,scaled.PixelFormat);
                try
                {
                    byte[] row = new byte[4 * width];
                    int plane = stride * rows;
                    for (int y=0;y<height;y++)
                    {
                        Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),row,0,row.Length);
                        int p = (y+pad)*stride+pad;
                        for (int x=0;x<width;x++,p++)
                        {
                            data[p] = row[4*x] / 127.5f - 1;
                            data[p+plane] = row[4*x+1] / 127.5f - 1;
                            data[p+2*plane] = row[4*x+2] / 127.5f - 1;
                        }
                    }
                }
                finally { scaled.UnlockBits(bits); }
            }
            return OrtValue.CreateTensorValueFromMemory(data,new long[]{1,3,rows,stride});
        }

        private List<Rectangle> Detect(Bitmap image)
        {
            if (detector == null)
                using (var options=Options()) detector=new InferenceSession(detectorFile,options);
            const int pad=16;
            double scale = Math.Min(2, Math.Min(1600.0/image.Width, 1088.0/image.Height));
            scale = Math.Min(scale,Math.Sqrt(900000.0 / image.Width / image.Height));
            int w = Math.Max(1,(int)Math.Round(image.Width*scale)), h = Math.Max(1,(int)Math.Round(image.Height*scale));
            int stride = RoundUp(w+pad*2), rows = RoundUp(h+pad*2);
            using (var input = Input(image,new Rectangle(Point.Empty,image.Size),w,h,stride,rows,pad))
            using (var output = detector.Run(run,detector.InputNames,new[]{input},detector.OutputNames))
            {
                var heat = output[0].GetTensorDataAsSpan<float>();
                if (heat.Length!=stride*rows) throw new InvalidDataException("文字检测模型输出异常。");
                return Regions.Find(heat,stride,rows,pad,w,h,image.Size);
            }
        }

        internal List<Glyph> ReadLine(Bitmap image, Rectangle box)
        {
            int width = Math.Min(2048,(int)Math.Ceiling(48.0*box.Width/box.Height));
            int stride = Math.Max(320,RoundUp(width));
            var glyphs = new List<Glyph>();
            using (var input=Input(image,box,width,48,stride,48,0))
            using (var output=reader.Run(run,reader.InputNames,new[]{input},reader.OutputNames))
            {
                var values = output[0].GetTensorDataAsSpan<float>();
                int count = alphabet.Length;
                if (values.Length%count!=0) throw new InvalidDataException("文字模型与字典不匹配。");
                int steps = values.Length/count;
                int last = -1;
                double score=0;
                for (int t=0;t<steps;t++)
                {
                    var frame=values.Slice(t*count,count);
                    int id=0;
                    for(int i=1;i<count;i++) if(frame[i]>frame[id]) id=i;
                    if (id!=0 && id!=last)
                    {
                        score+=frame[id];
                        glyphs.Add(new Glyph { Text=alphabet[id],Step=t });
                    }
                    last=id;
                }
                if (score < glyphs.Count*0.52) glyphs.Clear();
                if (glyphs.Count==0) return glyphs;
                // A CTC peak marks a character position. Interpolate boundaries between peaks.
                float unit = (float)box.Width*stride/width/steps;
                float left = box.Left;
                for (int i=0;i<glyphs.Count;i++)
                {
                    float right = i+1==glyphs.Count ? box.Right :
                        box.Left+(glyphs[i].Step+glyphs[i+1].Step+1)*unit/2;
                    right = Math.Min(box.Right-0.01f*(glyphs.Count-i-1),Math.Max(left+0.01f,right));
                    glyphs[i].Box = RectangleF.FromLTRB(left,box.Top,right,box.Bottom);
                    left=right;
                }
            }
            return glyphs;
        }
    }
}
