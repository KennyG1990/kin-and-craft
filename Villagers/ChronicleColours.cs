using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // A woven field and a central charge. Only a colour seed crosses the network.
    internal static class VillageArms
    {
        static readonly int[] Dyes={0x314553,0x703428,0x384628,0x432f49,0x783e20,0x21504c,0x362d28,0x3b435d};
        static readonly int[] Thread={0xe6ce89,0xdbc9a7,0xd5935e,0xc5cead};
        internal static void Paint(Context p,uint seed,double x,double y,double scale)
        {
            p.Save();
            p.Translate(x,y); p.Scale(scale,scale);
            int dye=Dyes[seed%8], light=Thread[(seed>>3)%4], other=Dyes[(seed%8+1+(seed>>5)%7)%8];
            void Bar(int i,int j,int w,int h,int colour)
            {
                p.SetSourceRGB((colour>>16)/255d,(colour>>8&255)/255d,(colour&255)/255d);
                p.Rectangle(i,j,w,h); p.Fill();
            }
            Bar(0,0,32,2,0x463325); Bar(1,0,30,1,0xb68850);
            for (int i=3;i<29;i++)
            {
                int end=36-Math.Abs(i-16)/2;
                Bar(i,2,1,end,0x37291e);
                Bar(i,2,1,end-2,light);
                if (i<5 || i>26) continue;
                Bar(i,3,1,end-5,(i%3==0 ? -0x060606 : 0)+dye);
                int edge=((seed>>9)%3) switch { 0u=>8+Math.Abs(i-16),1u=>8+i/2,_=>13 };
                Bar(i,edge,1,end-edge-2,other);
            }
            // Diamond, wheat, watchtower, and mountain chevron.
            switch ((seed>>12)%4)
            {
                case 0:
                    for (int j=-8;j<=8;j++) Bar(15-(8-Math.Abs(j)),17+j,2+2*(8-Math.Abs(j)),1,light);
                    Bar(14,14,4,7,dye); Bar(12,16,8,3,dye);
                    break;
                case 1:
                    Bar(15,7,2,22,light);
                    for (int j=0;j<5;j++) for (int i=0;i<5;i++)
                    { Bar(10+i,8+3*j+i,1,2,light); Bar(21-i,8+3*j+i,1,2,light); }
                    break;
                case 2:
                    Bar(10,13,12,12,light); Bar(9,11,14,4,light);
                    for (int j=9;j<22;j+=5) Bar(j,8,4,4,light);
                    Bar(14,19,4,6,dye); Bar(15,14,2,3,dye);
                    break;
                default:
                    for (int i=7;i<25;i++) Bar(i,10+Math.Abs(i-16),1,4,light);
                    Bar(14,20,4,4,light);
                    break;
            }
            for (int i=0;i<6;i++) if ((seed&(1u<<(i+15)))!=0) Bar(7+3*i,4,2,2,light);
            p.Restore();
        }
    }

    // Like the village map, display an opt-in field overlay. Never replace an entrance block.
    internal sealed class ChronicleOverlay : IRenderer
    {
        const int Slot=5926;
        readonly ICoreClientAPI api;
        readonly List<Vec3d> banners=new();
        LoadedTexture arms;
        long until;
        int dimension;
        public double RenderOrder=>.41;
        public int RenderRange=>64;
        internal bool Active=>until!=0;
        internal int Flags=>banners.Count;
        internal int Blocks { get; private set; }

        internal ChronicleOverlay(ICoreClientAPI api)
        {
            this.api=api;
            api.Event.RegisterRenderer(this,EnumRenderStage.Ortho,"kinandcraft-works");
        }
        internal void Show(ChronicleView view)
        {
            Hide();
            if (api.World?.Player?.Entity is not { } player) return;
            dimension=player.Pos.Dimension;
            var points=new List<BlockPos>();
            var colours=new List<int>();
            foreach (var site in view.Sites.Where(s=>s.Dimension==dimension))
            {
                if (site.Entrance) banners.Add(new(site.X+.5,site.Y+3+dimension*BlockPos.DimensionBoundary,site.Z+.5));
                foreach (var cell in site.Cells)
                {
                    points.Add(new(cell[0],cell[1],cell[2],dimension));
                    colours.Add(site.Finished ? ColorUtil.ToRgba(160,55,70,217) : ColorUtil.ToRgba(120,58,174,244));
                }
            }
            if (points.Count==0 && banners.Count==0) return;
            until=api.ElapsedMilliseconds+120000;
            Blocks=points.Count;
            api.World.HighlightBlocks(api.World.Player,Slot,points,colours);
            if (banners.Count==0) return;
            using var surface=new ImageSurface(Format.Argb32,128,160);
            using var pen=new Context(surface);
            VillageArms.Paint(pen,view.Seal,0,0,4);
            arms=new LoadedTexture(api);
            api.Gui.LoadOrUpdateCairoTexture(surface,false,ref arms);
        }
        public void OnRenderFrame(float dt,EnumRenderStage stage)
        {
            if (!Active) return;
            if (api.World?.Player?.Entity is not { } player || player.Pos.Dimension!=dimension ||
                api.ElapsedMilliseconds>=until) { Hide(); return; }
            foreach (var at in banners)
            {
                double distance=Math.Sqrt(at.SquareDistanceTo(player.CameraPos));
                if (distance>56) continue;
                var spot=MatrixToolsd.Project(at,api.Render.PerspectiveProjectionMat,api.Render.PerspectiveViewMat,
                    api.Render.FrameWidth,api.Render.FrameHeight);
                if (spot.Z<0) continue;
                float w=(float)Math.Clamp(540/(1+distance),20,88);
                api.Render.Render2DTexturePremultipliedAlpha(arms.TextureId,(float)spot.X-w/2,
                    api.Render.FrameHeight-(float)spot.Y-1.25f*w,w,w*1.25f,20);
            }
        }
        internal void Hide()
        {
            if (!Active) return;
            until=0; Blocks=0; banners.Clear();
            arms?.Dispose(); arms=null;
            if (api.World?.Player!=null) api.World.HighlightBlocks(api.World.Player,Slot,new List<BlockPos>());
        }
        public void Dispose()
        {
            Hide();
            api.Event.UnregisterRenderer(this,EnumRenderStage.Ortho);
        }
    }
}
