using System;
using System.Collections.Generic;
using AulaRgbStudio;
internal static class AuroraSample {
    public static void Main(string[] args) {
        const int w=96, h=32, n=36;
        var frames = new List<Tuple<byte[],int>>();
        double[,] palette = { {45,28,106}, {130,61,236}, {239,91,193}, {85,65,190}, {40,195,228}, {70,244,185}, {45,28,106} };
        for(int f=0;f<n;f++) {
            var rgb=new byte[w*h*3];
            for(int y=0;y<h;y++) for(int x=0;x<w;x++) {
                double a=(double)f/n;
                double phase=(double)x/w + .24*y/h + .115*Math.Sin(2*Math.PI*((double)y/h + a)) - a;
                phase=(phase-Math.Floor(phase))*6;
                int k=Math.Min(5,(int)phase); double t=phase-k; t=t*t*(3-2*t);
                for(int c=0;c<3;c++) rgb[3*(y*w+x)+c]=(byte)Math.Round(palette[k,c]*(1-t)+palette[k+1,c]*t);
            }
            frames.Add(Tuple.Create(rgb,80));
        }
        AnimatedGifExporter.SaveGif(args[0],w,h,frames);
    }
}
