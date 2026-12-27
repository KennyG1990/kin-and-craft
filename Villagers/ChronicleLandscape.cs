using System;
using Cairo;

namespace VillageSample
{
    internal sealed partial class ChronicleBook
    {
        // Paint the spread at a two-pixel pitch, like a block texture. Fixed seed so that
        // individual shingles, pine boughs and distant ridges stay put across page turns.
        void Landscape(int x,int y)
        {
            pen.Save();
            pen.Translate(x,y);
            pen.Scale(2,2);
            pen.Antialias=Antialias.None;
            pen.Rectangle(0,0,154,51); pen.Clip();
            var rng=new Random(731);
            int Tone(int c,int n) => c+0x010101*rng.Next(-n,n+1);
            void Patch(int a,int b,int w,int h,int c,int rough=9)
            {
                Box(a,b,w,h,c);
                for (int i=0;i<w*h/3;i++) Box(a+rng.Next(w),b+rng.Next(h),1,1,Tone(c,rough));
            }
            // Strata of daylight, high clouds, broken escarpments and the tree line.
            for (int j=0;j<36;j++) Box(0,j,154,1,0x9ea6a1+0x020100*j);
            for (int i=0;i<22;i++) Box(rng.Next(151),rng.Next(4,21),rng.Next(4,27),1,0xd8c9ac);
            for (int layer=0;layer<3;layer++)
            {
                int rise=0;
                for (int a=0;a<154;a+=2)
                {
                    rise=Math.Clamp(rise+rng.Next(-2,3),-4,4);
                    int b=16+layer*8+rise+(int)(5*Math.Sin(a*.092+layer*3));
                    int stone=layer==0 ? 0x878a80 : layer==1 ? 0x696e59 : 0x505638;
                    Box(a,b,2,44-b,Tone(stone,5));
                    if (layer==0 && b<14) Box(a,b,2,14-b,0xc1bca4);
                    if (layer==2) Box(a,b-rng.Next(5),1,6,stone);
                }
            }
            Patch(0,38,154,13,0x79743f,21);
            void Fir(int a,int floor,int h)
            {
                Box(a,floor-h,1,h,0x382f20);
                for (int j=1;j<h-3;j++)
                {
                    int w=1+j/5-(j%5<2 ? 1 : 0);
                    int b=floor-h+j;
                    Box(a-w,b,w+1,1,Tone(0x4a5031,12));
                    Box(a,b,w+rng.Next(2),1,Tone(0x2f3928,9));
                    if (w>1) Box(a-w-1,b,2,1,Tone(0x73713d,12));
                }
            }
            void Cottage(int a,int b,int roof,int length)
            {
                int half=roof-2;
                Patch(a-half,b,2*half,11,0xbca376);
                Patch(a+half,b,length,11,0x725239);
                Patch(a-half,b+8,2*half+length,3,0x574d41);
                Patch(a+length-4,b-roof-3,3,9,0x58483a);
                Box(a+length-5,b-roof-4,5,1,0x3d3329);
                for (int j=0;j<=roof;j++)
                {
                    int f=b-roof+j;
                    Box(a-j,f,j*2,1,Tone(0x95724a,10));
                    Box(a-j-1,f,2,1,0x533722);
                    Patch(a+j,f,length+2,1,j%3==0 ? 0x644427 : 0x896039,18);
                    Box(a+j-1,f,2,1,0x463221);
                }
                Box(a-half-3,b,2*roof+length+2,2,0x38291e);
                Box(a,b-roof,1,roof,0x493222);
                Box(a-2,b-6,4,4,0x392a1e);
                foreach (int k in new[]{a-half,a-3,a+2,a+half-1,a+half+length-1})
                    Box(k,b+1,2,9,0x453323);
                Patch(a-1,b+4,3,7,0x36281e);
                for (int k=a+half+3;k<a+half+length-2;k+=6)
                {
                    Box(k,b+3,4,5,0x35291f);
                    Box(k+1,b+4,2,3,0xe6ad53);
                    Box(k+1,b+5,2,1,0xa76a32);
                }
            }
            for (int a=5;a<154;a+=rng.Next(4,10)) Fir(a,39,rng.Next(9,25));
            Cottage(41,29,9,13); Cottage(103,28,10,17);
            Cottage(70,32,15,22);
            for (int j=0;j<9;j++) Patch(67-j*2,43+j,6+j,1,0xa78b60,16);
            for (int a=0;a<154;a+=2)
            {
                if (a>51 && a<79) continue;
                int ground=rng.Next(45,50);
                Box(a,ground,2,7,Tone(0x434427,13));
                if (a%4==0) Box(a,ground-3,1,4,0x52512c);
                if (a%6==0) Box(a,ground-4,1,1,0xd6af54);
            }
            Fir(26,44,31); Fir(11,48,46); Fir(128,45,26); Fir(141,49,43);
            pen.Restore();
            Box(x-2,y-2,312,2,Shadow); Box(x-2,y+102,312,2,Shadow);
            Box(x-2,y,2,102,Shadow); Box(x+308,y,2,102,Shadow);
        }
    }
}
