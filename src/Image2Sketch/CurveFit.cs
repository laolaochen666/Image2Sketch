using System;
using System.Collections.Generic;

using OpenCvSharp;

namespace Image2Sketch
{
    // Each span includes both end points. Neighbours share exactly the same coordinates.
    internal static class CurveFit
    {
        public static List<Point2d[]> Fit(Point[] raw, double sigma, double epsilon)
        {
            int n = raw.Length;
            var breaks = new List<int>();
            var index = new Dictionary<Point,int>();
            for (int i=0;i<n;i++) index[raw[i]]=i;
            if (index.Count != n) throw new InvalidOperationException("轮廓存在重叠像素，请加粗细线或切换到折线模式。");
            // Detect turns on a simplified outline, not the staircase of raw pixels.
            var corners = Cv2.ApproxPolyDP(raw, Math.Max(1.1, epsilon), true);
            for(int i=0;i<corners.Length;i++)
            {
                Point p=corners[i], a=corners[(i+corners.Length-1)%corners.Length], b=corners[(i+1)%corners.Length];
                double ax=a.X-p.X, ay=a.Y-p.Y, bx=b.X-p.X, by=b.Y-p.Y;
                double la=Math.Sqrt(ax*ax+ay*ay), lb=Math.Sqrt(bx*bx+by*by);
                if(Math.Min(la,lb)>=3 && ax*bx+ay*by > -0.32*la*lb) breaks.Add(index[p]);
            }
            breaks.Sort();
            bool loop=breaks.Count==0;
            if(loop) breaks.Add(0);
            var result=new List<Point2d[]>();
            for(int k=0;k<breaks.Count;k++)
            {
                int start=breaks[k], end=k+1<breaks.Count?breaks[k+1]:breaks[0]+n;
                int len=end-start;
                double s=Math.Min(sigma,len/12.0);
                int radius=(int)Math.Ceiling(3*s);
                Point2d Sample(int j)
                {
                    if(!loop && (j==0 || j==len)) {
                        Point p=raw[(start+j)%n]; return new Point2d(p.X,p.Y);
                    }
                    double x=0,y=0,w=0;
                    int r=loop?radius:Math.Min(radius,Math.Min(j,len-j));
                    for(int t=-r;t<=r;t++)
                    {
                        Point p=raw[(start+j+t+n)%n];
                        double weight=Math.Exp(-0.5*t*t/(s*s));
                        x+=weight*p.X; y+=weight*p.Y; w+=weight;
                    }
                    return new Point2d(x/w,y/w);
                }
                // Keep true straight sides as lines. Other spans get evenly spaced fitting points.
                Point first=raw[start], last=raw[end%n];
                double dx=last.X-first.X, dy=last.Y-first.Y;
                double limit=Math.Max(0.7,epsilon*0.65)*Math.Sqrt(dx*dx+dy*dy);
                bool line=end-start<n;
                for(int j=start+1;line && j<end;j++)
                    if(Math.Abs((raw[j%n].X-first.X)*dy-(raw[j%n].Y-first.Y)*dx)>limit) line=false;
                int count=line?1:Math.Min(len,Math.Max(len==n?10:3,(int)Math.Ceiling(len/Math.Max(2.0,2*s+epsilon))));
                var span=new Point2d[count+1];
                for(int j=0;j<=count;j++) span[j]=Sample((int)Math.Round((double)len*j/count));
                result.Add(span);
            }
            return result;
        }
    }
}

