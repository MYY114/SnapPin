using System;
using System.Drawing;
using System.Collections;
using System.Reflection;
using System.IO;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;

internal static partial class Checks
{
    static void CheckOcr(string folder)
    {
        var b = Blank(750,170);
        using(var g = Graphics.FromImage(b))
        using(var font = new Font("Microsoft YaHei UI",26))
        {
            g.DrawString("文字识别 测试",font,Brushes.Black,15,12);
            g.DrawString("SnapPin 2026",font,Brushes.Black,15,82);
        }
        var task = (Task)T("LocalOcr").GetMethod("ReadAsync").Invoke(null, new object[]{ b,"zh-Hans-CN",CancellationToken.None });
        task.GetAwaiter().GetResult();
        var words=(IList)task.GetType().GetProperty("Result").GetValue(task);
        if (folder != null)
        {
            Directory.CreateDirectory(folder);
            using (var f = (Form)Activator.CreateInstance(T("OcrForm"),new object[]{null,words}))
                Render(f,Path.Combine(folder,"ocr"),()=>Call(f,"Display",words));
        }
        using (var pin=(Form)Activator.CreateInstance(T("PinForm"),Blank(750,170)))
        {
            Set(pin,"_words",words);
            Set(pin,"_startWord",0);
            Set(pin,"_endWord",words.Count-1);
            var bmp=(Bitmap)Field(pin,"_bmp");
            var orig=Pixels(bmp);
            RectangleF firstBox=(RectangleF)Field(words[0],"Box");
            var hit = new Point(1+(int)(firstBox.X+firstBox.Width/2),1+(int)(firstBox.Y+firstBox.Height/2));
            Check((int)Call(pin,"WordAt",hit)==0,"pin selection");
            var menu = (ToolStripDropDown)Call(pin,"WordMenu");
            menu.PerformLayout();
            Check(menu.Items.Count==6 && menu.Items[0].Bounds.Right<=menu.Items[1].Bounds.Left,"selection menu");
            if (folder!=null)
            {
                menu.Size=menu.GetPreferredSize(Size.Empty);
                using (var picture=new Bitmap(menu.Width,menu.Height))
                {
                    menu.DrawToBitmap(picture,new Rectangle(Point.Empty,menu.Size));
                    picture.Save(Path.Combine(folder,"actions.png"),System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            foreach (string style in new[] { "高亮", "下划线", "波浪线", "删除线" })
            {
                Set(pin,"_startWord",words.Count-1);
                Set(pin,"_endWord",0);
                Call(pin,"Mark",style);
                Check(((ICollection)Field(pin,"_marks")).Count==1,"mark");
                Check(!System.Linq.Enumerable.SequenceEqual(orig, Pixels(bmp)), "mark drawn");
                Call(pin,"UndoMark");
                Equal(orig,bmp,"undo pin");
            }
            for (int i=0; i<13; ++i)
            {
                Set(pin,"_startWord",0);
                Set(pin,"_endWord",0);
                Call(pin,"Mark","高亮");
            }
            Check(((ICollection)Field(pin,"_marks")).Count==12,"undo limit");
        }
        string text="";
        foreach(var word in words) text+=Field(word,"Text");
        Console.WriteLine(text);
        Check(text.Contains("文字识别") && text.Contains("测试") && text.Contains("2026"), "OCR");

        var tall = Blank(550,1960);
        using (var g = Graphics.FromImage(tall))
        using (var font = new Font("Segoe UI",25))
        {
            g.DrawString("April 2026",font,Brushes.Black,12,16);
            g.DrawString("Summer 1234",font,Brushes.Black,12,1380);
            g.DrawString("June 5678",font,Brushes.Black,12,1800);
        }
        task=(Task)T("LocalOcr").GetMethod("ReadAsync").Invoke(null,new object[]{tall,"en",CancellationToken.None});
        task.GetAwaiter().GetResult();
        words=(IList)task.GetType().GetProperty("Result").GetValue(task);
        string joined=(string)T("OcrForm").GetMethod("Join",BindingFlags.Static|BindingFlags.NonPublic)
            .Invoke(null,new object[]{words,0,words.Count-1});
        Console.WriteLine(joined);
        Check(joined.Contains("2026") && joined.Contains("5678") && joined.Contains("1234") &&
            joined.IndexOf("1234")==joined.LastIndexOf("1234"),"long image overlap");
    }

    static void CheckVideo(string folder)
    {
        Directory.CreateDirectory(folder);
        string mp4 = Path.GetFullPath(Path.Combine(folder,"capture.mp4"));
        string gif = Path.GetFullPath(Path.Combine(folder,"cut.gif"));
        string cut = Path.GetFullPath(Path.Combine(folder,"cut.mp4"));
        Rectangle rect = new Rectangle(20,20,1280,720);
        object rec = Activator.CreateInstance(T("Recording"),rect,20);
        string temp = (string)Field(rec,"FilePath");
        try
        {
            using (var f = (Form)Activator.CreateInstance(T("RecordForm"),rect))
                Render(f,Path.Combine(folder,"record"));
            using (Bitmap chart=Sample(1280,720,300,180))
            {
                Action<Bitmap,int> frame = (bitmap,n) =>
                {
                    using(var g=Graphics.FromImage(bitmap))
                    {
                        g.DrawImageUnscaled(chart,0,0);
                        g.FillRectangle(Brushes.RoyalBlue,300,550,10+n*8,12);
                        g.FillRectangle(n < 20 ? Brushes.Red : Brushes.Green,0,0,85,85);
                    }
                    if (n==59) Set(rec,"Stopping",true);
                };
                Call(rec,"Encode",CancellationToken.None,frame);
            }
            Check((int)Field(rec,"Frames")==60,"frames");
            var save=T("Video").GetMethod("Export",BindingFlags.Static | BindingFlags.NonPublic);
            save.Invoke(null,new object[]{temp,mp4,0d,3d,true,CancellationToken.None});
            save.Invoke(null,new object[]{temp,cut,1.1d,2.6d,false,CancellationToken.None});
            save.Invoke(null,new object[]{temp,gif,1.1d,2.6d,false,CancellationToken.None});
            using(var b=Image.FromFile(gif))
            {
                int count=b.GetFrameCount(System.Drawing.Imaging.FrameDimension.Time);
                Console.WriteLine("GIF frames "+count+" "+b.Size);
                Check(count==18 && b.Width==960,"GIF trim length");
                var c=((Bitmap)b).GetPixel(20,20);
                Check(c.G>c.R,"trimmed content");
            }
            using (var f=(Form)Activator.CreateInstance(T("ClipForm"),temp,3d,false))
            {
                var range=Field(f,"_range");
                Call(range,"SetRange",1.1d,2.6d);
                Call(f,"UpdateTimes");
                Render(f,Path.Combine(folder,"trim"),()=>{
                    Call(f,"Preview",false);
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    while(Field(f,"_reader")!=null && timer.ElapsedMilliseconds<10000)
                    { Application.DoEvents(); Thread.Sleep(10); }
                    Check(((Bitmap)Field(f,"_image")).GetPixel(50,17).G>60,"preview decoded");
                });
            }
            Check(!File.Exists(temp),"temp cleanup");
            var tiny = Activator.CreateInstance(T("Recording"),new Rectangle(0,0,165,91),30);
            var single = (string)Field(tiny,"FilePath");
            var tinyGif = Path.Combine(folder,"one.gif");
            try
            {
                Action<Bitmap,int> frame=(bitmap,n) =>
                {
                    using (var g=Graphics.FromImage(bitmap)) g.Clear(Color.RoyalBlue);
                    Set(tiny,"Stopping",true);
                };
                Call(tiny,"Encode",CancellationToken.None,frame);
                save.Invoke(null,new object[]{single,tinyGif,0d,1.0/30,true,CancellationToken.None});
                using (var b = Image.FromFile(tinyGif)) Check(b.Width==166 && b.Height==92,"one frame and odd dimensions");
                var cancelled = new CancellationToken(true);
                try { save.Invoke(null,new object[]{single,mp4,0d,1.0/30,true,cancelled}); throw new Exception("cancelled export"); }
                catch (TargetInvocationException e) when (e.InnerException is OperationCanceledException) { }
            }
            finally { if(File.Exists(single)) File.Delete(single); if(File.Exists(tinyGif)) File.Delete(tinyGif); }
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
    }
}
