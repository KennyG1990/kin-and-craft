using System;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace VillageSample
{
    // Bind the original controls to the same stock as the Chronicle. Each page still
    // owns its native fields, focus, list navigation and map coordinate transform.
    internal sealed partial class ChronicleBook
    {
        internal static double[] Pigment(int colour) =>
            new[]{(colour>>16)/255d,(colour>>8&255)/255d,(colour&255)/255d,1d};
        internal static CairoFont Letter(bool small=false,bool heading=false) =>
            (small ? CairoFont.WhiteDetailText() : CairoFont.WhiteSmallText())
                .WithColor(Pigment(heading ? Rust : Ink)).WithStroke(new double[4],0)
                .WithWeight(heading ? FontWeight.Bold : FontWeight.Normal);

        const int Head=48;
        internal ElementBounds Bind(GuiComposer composer,ElementBounds tabs,int section,int width,string heading,
            out ElementBounds body)
        {
            var sheet=ElementBounds.Fixed(-11,6,width+22,Head+22).FixedUnder(tabs);
            body=ElementBounds.Fixed(0,6+Head,width,0).FixedUnder(tabs);
            composer.AddStaticCustomDraw(sheet,(ctx,_,bounds)=>{
                double w=width+22,h=bounds.fixedHeight;
                ctx.Save();
                pen=ctx;
                try
                {
                    ctx.Translate(bounds.drawX,bounds.drawY);
                    ctx.Scale(bounds.InnerWidth/w,bounds.InnerHeight/h);
                    Box(0,0,w,h,Ink); Box(2,2,w-4,h-4,Gold);
                    Box(3,3,w-6,h-6,0x5a3924);
                    Box(5,5,w-10,h-10,0xe8d4ad);
                    Box(6,6,w-12,h-12,0xefdebb);
                    var grain=new Random(73+section);
                    ctx.SetSourceRGBA(.35,.19,.08,.037);
                    for (int i=0;i<w*h/82;i++)
                        ctx.Rectangle(grain.Next(6,(int)w-9),grain.Next(6,(int)h-7),grain.Next(1,5),1);
                    ctx.Fill();
                    for (int i=0;i<6;i++)
                    {
                        ctx.SetSourceRGBA(.25,.11,.03,.03);
                        ctx.Rectangle(5+i,5+i,w-10-2*i,h-10-2*i);
                        ctx.Stroke();
                    }
                    Box(10,9,w-20,35,0xe3c99b);
                    Box(10,43,w-20,1,Gold);
                    Box(10,44,w-20,1,Ivory);
                    Stamp(section,17,12);
                    Text(heading,57,33,20,Ink,w-230,false,true);
                    // A cropped woodcut, inset into the head of each sheet.
                    ctx.Save();
                    ctx.Rectangle(w-167,10,156,33); ctx.Clip();
                    ctx.Translate(w-169,section==1 ? -4 : 0);
                    ctx.Scale(.52,.52);
                    Landscape(0,0,section switch {
                        0=>EnumSeason.Spring,1=>EnumSeason.Summer,2=>EnumSeason.Fall,
                        3=>EnumSeason.Winter,_=>EnumSeason.Summer});
                    ctx.Restore();
                    Box(w-168,9,2,35,Shadow);
                    if (section==0)
                    {
                        Box(11,Head,w-22,22,0xdac39a);
                        Box(11,Head+22,w-22,1,Gold);
                        Box(219,Head+4,1,14,Gold); Box(469,Head+4,1,14,Gold);
                    }
                    if (section==1)
                    {
                        Box(170,Head+10,1,h-Head-22,Faint);
                        Box(w-228,Head+10,1,h-Head-22,Faint);
                    }
                }
                finally { pen=null; ctx.Restore(); }
            });
            return sheet;
        }

        // Printer's ornaments on short pages only. The marks carry no map or stock data.
        internal void Tailpiece(GuiComposer composer,ElementBounds body,int section,int width)
        {
            composer.AddStaticCustomDraw(ElementBounds.Fixed(0,100,width,48).FixedUnder(body),(ctx,_,b)=>{
                ctx.Save();
                pen=ctx;
                try
                {
                    ctx.Translate(b.drawX+b.InnerWidth/2,b.drawY);
                    ctx.Scale(b.InnerHeight/24,b.InnerHeight/24);
                    ctx.Antialias=Antialias.None;
                    for (int side=-1;side<=1;side+=2)
                    {
                        ctx.Save(); ctx.Scale(side,1);
                        Box(34,13,69,1,Faint); Box(40,15,45,1,0xd8bd90);
                        for(int n=0;n<3;n++) Box(32+n*4,12-n,2,2,Gold);
                        ctx.Restore();
                    }
                    if (section==3)
                    {
                        foreach(int x in new[]{-23,-15,15,23})
                        {
                            int top=Math.Abs(x)==15 ? 5 : 9;
                            Box(x,top,1,20-top,Shadow);
                            for(int i=0;i<3;i++)
                                for(int j=0;j<=i+2;j++) Box(x-j,top+3*i+j,j*2+1,1,Gold);
                        }
                        for(int i=0;i<9;i++) Box(-i,3+i,i*2+1,1,Shadow);
                        Box(-6,12,13,7,Gold); Box(-1,14,3,5,Shadow);
                        Box(-5,13,2,2,Ivory); Box(4,13,2,2,Ivory);
                        Box(-28,19,57,1,Faint);
                    }
                    else
                    {
                        Box(-16,9,29,2,Shadow);
                        for(int j=0;j<5;j++) Box(-15+j*2,11+j,27-j*3,1,Gold);
                        Box(-4,15,10,3,Shadow); Box(-8,18,18,2,Gold);
                        Box(-7,3,10,5,Shadow); Box(3,5,15,2,Gold);
                        Box(-5,3,1,5,Ivory); Box(-17,20,34,1,Faint);
                    }
                }
                finally { pen=null; ctx.Restore(); }
            });
        }

        // A pair of heads, timber roof, quill, compass rose and joiner's mallet.
        void Stamp(int section,int x,int y)
        {
            pen.Save();
            pen.Translate(x,y);
            Box(0,0,30,30,Shadow); Box(1,1,28,28,Gold);
            Box(2,2,26,26,section%2==0 ? Pine : 0x53372b);
            const int thread=0xf1d597;
            void Mark(int a,int b,int w,int h) => Box(a,b,w,h,thread);
            switch (section)
            {
                case 0:
                    Mark(7,8,6,6); Mark(17,8,6,6);
                    Mark(5,18,9,5); Mark(16,18,9,5);
                    Mark(7,16,5,2); Mark(18,16,5,2);
                    break;
                case 1:
                    for (int i=0;i<10;i++) Mark(5+2*i,6+Math.Abs(5-i)*2,2,3);
                    Mark(8,15,3,8); Mark(19,15,3,8); Mark(11,21,8,2);
                    Mark(14,15,2,6);
                    break;
                case 2:
                    for (int i=0;i<16;i++) Mark(6+i,22-i,2,2);
                    for (int i=0;i<8;i++) Mark(12+i,12-i/2,3,6-i/2);
                    Mark(13,22,11,2);
                    break;
                case 3:
                    for (int i=-9;i<=9;i++)
                    {
                        int span=Math.Max(0,4-Math.Abs(i)/2);
                        Mark(15+i,15-span,1,span*2+1);
                        Mark(15-span,15+i,span*2+1,1);
                    }
                    Box(14,14,3,3,Rust);
                    break;
                case 6: // A clock.
                    Disc(15,15,10,thread); Disc(15,15,8,Pine);
                    Mark(14,8,2,8); Mark(14,14,6,2);
                    break;
                case 7: // Three fields and a way.
                    Mark(6,6,8,8); Mark(17,6,7,5); Mark(6,17,8,7); Box(17,14,7,10,Gold); Box(15,5,1,20,Rust);
                    break;
                default:
                    Mark(6,7,18,6); Mark(8,6,14,8); Mark(13,15,4,9);
                    Box(10,7,2,6,Gold); Box(18,7,2,6,Gold);
                    break;
            }
            pen.Restore();
        }

        // Native lists use the same light lettering as the game menu.
        internal static void Backdrop(GuiComposer composer,ElementBounds at)
        {
            composer.AddStaticCustomDraw(at,(ctx,_,b)=>{
                ctx.Save();
                ctx.SetSourceRGB(.39,.31,.23);
                ctx.Rectangle(b.drawX,b.drawY,b.InnerWidth,b.InnerHeight);
                ctx.Fill();
                ctx.Restore();
            });
        }

        internal static void Rule(GuiComposer composer,ElementBounds at,bool band=false)
        {
            // Fixed before text, so lines move with rows under translation or paging.
            composer.AddStaticCustomDraw(at,(ctx,_,b)=>{
                ctx.Save();
                ctx.SetSourceRGBA(.39,.24,.09,band ? .069 : .23);
                ctx.Rectangle(b.drawX,b.drawY,b.InnerWidth,b.InnerHeight);
                ctx.Fill();
                ctx.Restore();
            });
        }
    }
}
