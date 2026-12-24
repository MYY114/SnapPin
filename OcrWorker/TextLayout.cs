using System;
using System.Collections.Generic;
using System.Drawing;

namespace SnapPin.Ocr
{
    // For plain text screenshots, find empty scanlines before loading the detector.
    // If the background, margins or separation are ambiguous, defer to the model.
    internal sealed class TextLayout
    {
        private readonly byte[] pixels;
        private readonly int width, height;
        private const int Contrast = 28;

        internal TextLayout(byte[] pixels, int width, int height)
        {
            this.pixels=pixels;
            this.width=width;
            this.height=height;
        }

        private bool IsInk(int i, int bg)
        {
            return Math.Abs(pixels[i]-pixels[bg]) >= Contrast ||
                Math.Abs(pixels[i+1]-pixels[bg+1]) >= Contrast ||
                Math.Abs(pixels[i+2]-pixels[bg+2]) >= Contrast;
        }

        internal List<Rectangle> PlainRows()
        {
            var result = new List<Rectangle>();
            int top=-1, bottom=0, left=width, right=0, count=0;
            bool nonUniform=false;
            for(int y=0;y<height;y++)
            {
                int start=width, end=0, hits=0;
                for(int x=0,i=y*width*4;x<width;x++,i+=4)
                {
                    if(!IsInk(i,0))
                    {
                        if(!nonUniform && Math.Abs(pixels[i+1]-pixels[1])>8) nonUniform=true;
                        continue;
                    }
                    if(hits++==0) start=x;
                    end=x+1;
                }
                if(hits>0)
                {
                    if(hits>width*0.85) return null;
                    if(top<0) top=y;
                    bottom=y+1;
                    left=Math.Min(left,start);
                    right=Math.Max(right,end);
                    count+=hits;
                }
                if(top<0 || (y<bottom+1 && y<height-1)) continue;
                int h=bottom-top,w=right-left;
                double coverage=count/(double)(w*h);
                if(h<6 || h>110 || coverage<0.075 || coverage>0.68 || w<h || w>36*h) return null;
                int gap=0;
                for(int x=left;x<right;x++)
                {
                    int row=top;
                    while(row<bottom && !IsInk((row*width+x)*4,0)) row++;
                    gap=row==bottom ? gap+1 : 0;
                    if(gap>h*1.35) return null;
                }
                int pad=Math.Max(1,(int)Math.Round(h*0.1));
                var box=Rectangle.FromLTRB(Math.Max(0,left-pad),Math.Max(0,top-pad),
                    Math.Min(width,right+pad),Math.Min(height,bottom+pad));
                if(result.Count>0 && result[result.Count-1].Bottom>box.Top) return null;
                result.Add(box);
                top=-1;left=width;right=count=0;
            }
            return nonUniform && result.Count==0 ? null : result;
        }

        // Recover word spaces omitted by the Chinese dictionary. Require a visible
        // blank column run between the two CTC centres, never insert inside a token.
        internal void RestoreSpaces(List<Glyph> line, Rectangle box)
        {
            if(line.Count<2) return;
            int bg=(box.Top*width+box.Left)*4;
            for(int i=line.Count-1;i>0;i--)
            {
                var prev=line[i-1];
                var next=line[i];
                char a=prev.Text[prev.Text.Length-1], b=next.Text[0];
                if((a<128)==(b<128) || (!char.IsLetterOrDigit(a) && a!='%') || !char.IsLetterOrDigit(b)) continue;
                int left=(int)(prev.Box.Left+prev.Box.Width*0.5f);
                int right=(int)(next.Box.Left+next.Box.Width*0.5f);
                int widest=0, end=0, run=0;
                for(int x=left;x<right;x++)
                {
                    int y=box.Top;
                    while(y<box.Bottom && !IsInk((y*width+x)*4,bg)) y++;
                    run=y==box.Bottom ? run+1 : 0;
                    if(run>widest) { widest=run; end=x+1; }
                }
                if(widest<Math.Max(3,box.Height*0.23)) continue;
                int start=end-widest;
                if(start<=prev.Box.Left || end>=next.Box.Right) continue;
                prev.Box=RectangleF.FromLTRB(prev.Box.Left,box.Top,start,box.Bottom);
                next.Box=RectangleF.FromLTRB(end,box.Top,next.Box.Right,box.Bottom);
                line.Insert(i,new Glyph {Text=" ",Box=new RectangleF(start,box.Top,widest,box.Height)});
            }
        }
    }
}
