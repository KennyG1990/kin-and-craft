using System;
using Cairo;
using Vintagestory.API.Common;

namespace VillageSample
{
    internal sealed partial class ChronicleBook
    {
        // Paint the spread at a two-pixel pitch, like a block texture. Fixed seed so that
        // individual shingles, pine boughs and distant ridges stay put across page turns.
        void Landscape(int x,int y,EnumSeason season=EnumSeason.Fall)
        {
            pen.Save();
            pen.Translate(x,y);
            pen.Scale(2,2);
            pen.Antialias=Antialias.None;
            pen.Rectangle(0,0,154,51); pen.Clip();
            // Keep the same settlement in all four prints. Seasonal detail has its own
            // seed so changing the ground cover never moves a house or a ridge.
            bool frost=season==EnumSeason.Winter, bloom=season==EnumSeason.Spring;
            bool harvest=season==EnumSeason.Fall;
            var (sky,cloud,field,grass,road)=season switch
            {
                EnumSeason.Winter => (0x647a94,0xc5ccd2,0xc6cdd0,0x929d9d,0x948777),
                EnumSeason.Spring => (0x96b6bd,0xe2dbbd,0x829340,0x536036,0xa78b60),
                EnumSeason.Summer => (0x649db3,0xe9dcc0,0x9f963e,0x686326,0xb69961),
                _ => (0xb88d69,0xf2cca2,0xa47034,0x794422,0xa17a51)
            };
            var rng=new Random(731);
            int Tone(int c,int n) => c+0x010101*rng.Next(-n,n+1);
            void Patch(int a,int b,int w,int h,int c,int rough=9)
            {
                Box(a,b,w,h,c);
                for (int i=0;i<w*h/3;i++) Box(a+rng.Next(w),b+rng.Next(h),1,1,Tone(c,rough));
            }
            // Strata of daylight, high clouds, broken escarpments and the tree line.
            for (int j=0;j<36;j++) Box(0,j,154,1,sky+0x020100*j);
            for (int i=0;i<22;i++) Box(rng.Next(151),rng.Next(4,21),rng.Next(4,27),1,cloud);
            for (int layer=0;layer<3;layer++)
            {
                int rise=0;
                for (int a=0;a<154;a+=2)
                {
                    rise=Math.Clamp(rise+rng.Next(-2,3),-4,4);
                    int b=16+layer*8+rise+(int)(5*Math.Sin(a*.092+layer*3));
                    int stone=layer==0 ? (frost ? 0x8897a4 : 0x878a80) :
                        layer==1 ? (frost ? 0x617580 : 0x696e59) : (harvest ? 0x794227 : frost ? 0x45555a : 0x505638);
                    Box(a,b,2,44-b,Tone(stone,5));
                    int snowLine=frost ? 20 : bloom ? 15 : 12;
                    if (layer==0 && b<snowLine) Box(a,b,2,snowLine-b,0xdadbd0);
                    if (layer==2) Box(a,b-rng.Next(5),1,6,stone);
                }
            }
            Patch(0,38,154,13,field,21);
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
                    if (frost && j%5==2) Box(a-w,b,w+2,1,0xd5dce1);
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
                    if (frost)
                    {
                        Box(a+j+1,f,length+1,1,j%4==0 ? 0xb7c7d2 : 0xe1e6df);
                        Box(a-j-1,f,1,1,0xe1e6df);
                    }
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
            var detail=new Random(51);
            void Grove(int a,int b)
            {
                // A crooked fruit tree between the pines. Keep the bare branches in winter.
                Box(a,b,2,17,0x483121);
                for (int side=-1;side<=1;side+=2)
                    for (int j=0;j<8;j++)
                        Box(a+j*side,b+8-j,2,2,0x483121);
                for (int n=0;n<68;n++)
                {
                    int px=detail.Next(-10,11), py=detail.Next(-8,8);
                    if (px*px+py*py>97) continue;
                    int c=harvest ? (py<0 ? 0xc67628 : 0x914122) :
                        bloom ? (py<0 ? 0xafaf59 : 0x68752b) : (py<0 ? 0x798037 : 0x454f1a);
                    if (frost)
                    {
                        if (py<0 && n%4==0) Box(a+px/2,b+py/2,1,5,0x524940);
                        continue;
                    }
                    Box(a+px,b+py-1,4,4,c+0x010101*detail.Next(-13,13));
                    if (bloom && n%2==0) Box(a+px,b+py,2,2,n%4==0 ? 0xe2aba0 : 0xf6e3bd);
                    if (harvest && n%3==0) Box(a+px,b+py,2,1,0xe9a23c);
                }
            }
            Grove(22,26); Grove(119,23);
            Cottage(41,29,9,13); Cottage(103,28,10,17);
            Cottage(70,32,15,22);
            for (int j=0;j<9;j++) Patch(67-j*2,43+j,6+j,1,road,16);
            for (int a=0;a<154;a+=2)
            {
                if (a>51 && a<79) continue;
                int ground=rng.Next(45,50);
                Box(a,ground,2,7,Tone(grass,13));
                if (a%4==0) Box(a,ground-3,1,4,frost ? 0xe3e2d8 : 0x52512c);
                if (a%6==0) Box(a,ground-4,1,1,frost ? 0xdadce0 : bloom ? 0xffdcc2 : 0xd6af54);
                if (season==EnumSeason.Summer)
                {
                    int height=detail.Next(3,8);
                    Box(a,ground-height,1,height,0x916632);
                    Box(a,ground-height,1,3,0xe1bc63);
                }
            }
            Fir(11,48,46); Fir(141,49,43);
            if (frost)
            {
                for (int i=0;i<66;i++) Box(detail.Next(153),detail.Next(49),1,1,0xe5e9e8);
                for (int j=0;j<8;j++) Box(88+j/2,12-j,2+j/3,1,0xd5d7cf);
            }
            pen.Restore();
            Box(x-2,y-2,312,2,Shadow); Box(x-2,y+102,312,2,Shadow);
            Box(x-2,y,2,102,Shadow); Box(x+308,y,2,102,Shadow);
        }
    }
}
