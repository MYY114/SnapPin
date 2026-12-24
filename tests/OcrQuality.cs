using System;
using System.Drawing;
using System.Windows.Forms;
using System.Drawing.Text;
using System.Text;
using System.Collections;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

internal static partial class Checks
{
    // 同一组图在不同版本上运行。保留大小写、标点和数字，单独统计含空白的差异。
    private static int Distance(string a, string b)
    {
        var row = new int[b.Length+1];
        for (int i=0;i<row.Length;i++) row[i]=i;
        for (int i=1;i<=a.Length;i++)
        {
            int old = row[0]++;
            for(int j=1;j<=b.Length;j++)
            {
                int prev = row[j];
                row[j] = Math.Min(old + (a[i-1]==b[j-1]?0:1), 1+Math.Min(prev,row[j-1]));
                old = prev;
            }
        }
        return row[b.Length];
    }

    private static void OcrLayout(string folder)
    {
        System.IO.Directory.CreateDirectory(folder);
        var image = new Bitmap(670,215);
        using(var g = Graphics.FromImage(image))
        using(var gradient = new System.Drawing.Drawing2D.LinearGradientBrush(
            new Rectangle(0,0,670,52),Color.MidnightBlue,Color.Teal,0f))
        using(var title = new Font("Microsoft YaHei UI",21,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var body = new Font("Microsoft YaHei UI",16,GraphicsUnit.Pixel))
        {
            g.Clear(Color.White);
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.FillRectangle(gradient,0,0,670,52);
            g.DrawString("文件管理中心",title,Brushes.White,20,10);
            g.DrawString("最近访问的文件",body,Brushes.Black,22,68);
            g.DrawLine(Pens.LightGray,22,104,638,104);
            g.FillRectangle(Brushes.AliceBlue,21,116,616,34);
            g.DrawString("上海研发部月度报告.pdf",body,Brushes.DarkBlue,26,121);
            g.DrawString("2026-11-30",body,Brushes.DimGray,497,121);
            g.DrawString("本地备份已完成",body,Brushes.DarkGreen,22,164);
        }
        image.Save(System.IO.Path.Combine(folder,"panel.png"),System.Drawing.Imaging.ImageFormat.Png);
        var task=(Task)T("LocalOcr").GetMethod("ReadAsync").Invoke(null,new object[]{image,"zh-Hans-CN",CancellationToken.None});
        task.GetAwaiter().GetResult();
        var words=(IList)task.GetType().GetProperty("Result").GetValue(task);
        string joined=(string)T("OcrForm").GetMethod("Join",BindingFlags.Static|BindingFlags.NonPublic)
            .Invoke(null,new object[]{words,0,words.Count-1});
        Console.WriteLine(joined);
        Check((string)Field(words,"Engine")=="pp-ocr-v4","engine fallback");
        Check(joined.Contains("文件管理中心") && joined.Contains("最近访问") &&
            joined.Contains("报告") && joined.Contains("2026") && joined.Contains("完成"),"panel");
        using(var pin=(Form)Activator.CreateInstance(T("PinForm"),Blank(670,215)))
        {
            Set(pin,"_words",words);
            int hits=0;
            for(int i=0; i<words.Count; i++)
            {
                var b=(RectangleF)Field(words[i],"Box");
                var p=new Point(1+(int)((b.Left+b.Width/2)*(pin.Width-2)/670),
                    1+(int)((b.Top+b.Height/2)*(pin.Height-2)/215));
                if ((int)Call(pin,"WordAt",p)==i) hits++;
            }
            Console.WriteLine("Hit {0}/{1}",hits,words.Count);
            Check(hits>=0.90*words.Count,"glyph hit testing");
        }
        using(var cancel = new CancellationTokenSource())
        {
            task=(Task)T("LocalOcr").GetMethod("ReadAsync").Invoke(null,new object[]{Blank(640,480),"zh-Hans-CN",cancel.Token});
            cancel.CancelAfter(45);
            try { task.GetAwaiter().GetResult(); throw new Exception("scan cancellation"); }
            catch(OperationCanceledException) { }
        }
    }

    private static void OcrQuality(string language)
    {
        int errors=0,total=0,rawErrors=0,rawTotal=0;
        void Run(string name,int width,int height,int size,int offset,string font,Color fg,Color bg,string expected)
        {
            var image = new Bitmap(width,height);
            using (var g=Graphics.FromImage(image))
            using (var f=new Font(font,size,FontStyle.Regular,GraphicsUnit.Pixel))
            using (var brush=new SolidBrush(fg))
            {
                g.Clear(bg);
                g.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;
                int y=offset;
                foreach(string line in expected.Split('\n'))
                {
                    g.DrawString(line,f,brush,9,y,StringFormat.GenericTypographic);
                    y += size*2;
                }
            }
            var task=(Task)T("LocalOcr").GetMethod("ReadAsync").Invoke(null,new object[]{image,language,CancellationToken.None});
            task.GetAwaiter().GetResult();
            var words=(IList)task.GetType().GetProperty("Result").GetValue(task);
            var result=(string)T("OcrForm").GetMethod("Join",BindingFlags.Static|BindingFlags.NonPublic)
                .Invoke(null,new object[]{words,0,words.Count-1});
            result=result.Replace("\r","");
            foreach(var word in words)
            {
                var b=(RectangleF)Field(word,"Box");
                Check(b.Width>0 && b.Height>0 && b.Left>=-1 && b.Right<=width+1 && b.Top>=-1 && b.Bottom<=height+1,"bounds "+name);
            }
            rawErrors+=Distance(expected,result);
            rawTotal+=expected.Length;
            string Clean(string s) => s.Normalize(NormalizationForm.FormKC).Replace(" ","").Replace("\n","");
            int err=Distance(Clean(expected),Clean(result));
            errors+=err;
            total+=Clean(expected).Length;
            Console.WriteLine("{0} {1}/{2}  {3}",name,err,Clean(expected).Length,result.Replace("\n"," | "));
        }
        const string ya="Microsoft YaHei UI";
        Run("small",710,98,12,7,ya,Color.FromArgb(38,40,43),Color.White,
            "点击右上角的设置按钮，选择保存路径和图片格式。\n文字识别后，可以直接划选、复制或校对。\n按住鼠标左键拖动选区，松开后完成截图。");
        Run("dark",780,120,15,9,ya,Color.WhiteSmoke,Color.FromArgb(28,30,38),
            "深色模式下也要看清每一个字。\n项目进度 86.5%  剩余时间 03:28\n按 Ctrl+Shift+O 开始识别文字");
        Run("mixed",650,125,16,9,ya,Color.Black,Color.White,
            "SnapPin v2.6.1 支持 PNG、JPEG 和 BMP\nWindows 11 专业版 64 位操作系统\n本周新增 128 个任务，完成率 96.4%。");
        Run("receipt",510,100,14,5,ya,Color.FromArgb(12,70,115),Color.AliceBlue,
            "订单编号：AB-20261218-0735\n实付金额：￥1,268.50\n收货地址：杭州市西湖区文三路 88 号");
        Run("contrast",720,84,14,8,ya,Color.FromArgb(145,150,162),Color.FromArgb(244,246,250),
            "当前文档已自动保存至本地，请稍后重试。\n如果没有收到邮件，请检查垃圾邮件文件夹。");
        Run("code",840,110,15,7,"Consolas",Color.Gainsboro,Color.FromArgb(30,30,30),
            "var count = items.Length + 42;\nhttps://example.org/docs?id=123&lang=en\nsupport@example.com");
        Run("tight",410,21,13,1,ya,Color.Black,Color.White,"文件已保存到指定目录，请检查文件名。");
        Run("large",750,160,35,10,ya,Color.Black,Color.White,"文字识别测试\n春风吹过校园，花开了。");
        Run("wide",3440,120,13,28,ya,Color.Black,Color.White,"高分辨率屏幕上的小字号也应该被准确识别。");
        Run("long",550,2060,17,1355,ya,Color.Black,Color.White,"滚动长截图的第一行\n跨越分块边界的文字不能重复\n最后一行包含数字 7890");
        Run("english",640,90,14,12,"Segoe UI",Color.Black,Color.White,"Save as a new file or replace the original.\nVersion 3.14 is available now!");
        Run("serif",680,116,16,6,"SimSun",Color.Black,Color.White,"人工智能技术正在改变我们的生活。\n春眠不觉晓，处处闻啼鸟。\n夜来风雨声，花落知多少。");
        Console.WriteLine("Normalized edits {0}/{1}; exact edits {2}/{3}",errors,total,rawErrors,rawTotal);
    }
}
