using System;
using System.Collections.Generic;
using System.Drawing;

namespace SnapPin.Ocr
{
    // Screen text is normally horizontal. Extract connected DB probability regions directly;
    // no OpenCV runtime, contour images or full-size masks at desktop resolution.
    internal static class Regions
    {
        internal static List<Rectangle> Find(ReadOnlySpan<float> heat,int stride,int rows,int pad,int w,int h,Size size)
        {
            var mask=new byte[rows*stride];
            for(int y=pad;y<pad+h;y++)
                for(int i=y*stride+pad;i<y*stride+pad+w;i++)
                    if(heat[i]>0.30f) mask[i]=1;
            var result=new List<Rectangle>();
            var queue=new int[mask.Length];
            int[] offsets={-stride-1,-stride,-stride+1,-1,1,stride-1,stride,stride+1};
            for (int p=0;p<mask.Length && result.Count<600;p++)
            {
                if (mask[p]==0) continue;
                int left=stride,top=rows,right=0,bottom=0;
                int tail=1;
                queue[0]=p;
                mask[p]=0;
                double score=0;
                for(int cursor=0;cursor<tail;cursor++)
                {
                    int index=queue[cursor];
                    int x=index%stride,y=index/stride;
                    left=Math.Min(left,x);
                    right=Math.Max(right,x+1);
                    top=Math.Min(top,y);
                    bottom=Math.Max(bottom,y+1);
                    score+=heat[index];
                    foreach(int delta in offsets)
                    {
                        int next=index+delta;
                        if(mask[next]==0) continue;
                        mask[next]=0;
                        queue[tail++]=next;
                    }
                }
                if(right-left<3 || bottom-top<3 || score<tail*0.5 || tail<12) continue;
                // Expand the shrunken text kernel, clipped to real source pixels.
                double margin = 0.76 * (right-left)*(bottom-top)/(right-left+bottom-top);
                var rect=Rectangle.FromLTRB(
                    (int)Math.Max(0,Math.Floor((left-pad-margin)*size.Width/w)),
                    (int)Math.Max(0,Math.Floor((top-pad-margin)*size.Height/h)),
                    (int)Math.Min(size.Width,Math.Ceiling((right-pad+margin)*size.Width/w)),
                    (int)Math.Min(size.Height,Math.Ceiling((bottom-pad+margin)*size.Height/h)));
                if (rect.Width>=3 && rect.Height>=4) result.Add(rect);
            }
            result.Sort((a,b)=>a.Top.CompareTo(b.Top));
            // Sort words on the same baseline by x without a non-transitive sort comparator.
            for(int i=0;i<result.Count;)
            {
                int j=i+1;
                while(j<result.Count && result[j].Top-result[i].Top<Math.Min(result[i].Height,result[j].Height)*0.48) j++;
                if(j>i+1) result.Sort(i,j-i,ByLeft);
                i=j;
            }
            return result;
        }
        private static readonly IComparer<Rectangle> ByLeft=Comparer<Rectangle>.Create((a,b)=>a.Left.CompareTo(b.Left));
    }
}
