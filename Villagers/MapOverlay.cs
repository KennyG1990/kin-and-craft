using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #220. Colours the floors of rooms in the world, with their names over them and red marks where something is open.
    internal sealed class MapOverlay : IRenderer
    {
        const int Slot=5214, Holes=5215, Long=120000, Far=48;
        readonly ICoreClientAPI api; readonly System.Func<string,string> group;
        readonly List<(Vec3d At,LoadedTexture Text)> names=new();
        long until;
        internal int Shown {get; private set;} // Which building, or -1 for all of them.
        internal bool On => Shown!=0;

        internal MapOverlay(ICoreClientAPI api,System.Func<string,string> group) { this.api=api; this.group=group; api.Event.RegisterRenderer(this,EnumRenderStage.Ortho,"villagersample-map"); }

        public double RenderOrder => .4;
        public int RenderRange => 999;

        internal void Show(int which,IEnumerable<MapBuilding> buildings)
        {
            Hide();
            Shown=which; until=api.ElapsedMilliseconds+Long;
            int dimension=api.World.Player.Entity.Pos.Dimension;
            var floor=new List<BlockPos>(); var colours=new List<int>(); var holes=new List<BlockPos>();
            foreach (var b in buildings)
            {
                foreach (var r in b.Rooms)
                {
                    var (red,green,blue)=PlanDrawing.Colours[group(MapText.What(r))];
                    int colour=ColorUtil.ToRgba(130,(int)(blue*255),(int)(green*255),(int)(red*255));
                    var cells=FloorPlan.Cells(r).ToArray();
                    foreach (var c in cells) { floor.Add(new(c.X,c.Y-1,c.Z,dimension)); colours.Add(colour); }
                    string name=r.Name ?? MapText.Kind(MapText.What(r));
                    names.Add((new(cells.Average(c=>c.X)+.5,cells.Min(c=>c.Y)+1.6+dimension*BlockPos.DimensionBoundary,cells.Average(c=>c.Z)+.5),
                        api.Gui.TextTexture.GenTextTexture(name,CairoFont.WhiteSmallText().WithStroke(new double[] {0,0,0,.8},2),new TextBackground {FillColor=new double[] {.1,.07,.05,.65},Padding=5,Radius=3})));
                }
                holes.AddRange(b.Gaps.Select(g=>new BlockPos(g.X,g.Y,g.Z,dimension)));
            }
            api.World.HighlightBlocks(api.World.Player,Slot,floor,colours);
            api.World.HighlightBlocks(api.World.Player,Holes,holes,holes.Select(_=>ColorUtil.ToRgba(170,20,30,220)).ToList());
        }

        internal void Hide()
        {
            if (Shown==0) return;
            Shown=0;
            foreach (var (_,text) in names) text.Dispose();
            names.Clear();
            if (api.World?.Player==null) return;
            api.World.HighlightBlocks(api.World.Player,Slot,new List<BlockPos>());
            api.World.HighlightBlocks(api.World.Player,Holes,new List<BlockPos>());
        }

        public void OnRenderFrame(float dt,EnumRenderStage stage)
        {
            if (Shown==0) return;
            if (api.ElapsedMilliseconds>until) { Hide(); return; }
            var eye=api.World.Player.Entity.CameraPos;
            foreach (var (at,text) in names)
            {
                double away=at.SquareDistanceTo(eye);
                if (away>Far*Far) continue;
                var spot=MatrixToolsd.Project(at,api.Render.PerspectiveProjectionMat,api.Render.PerspectiveViewMat,api.Render.FrameWidth,api.Render.FrameHeight);
                if (spot.Z<0) continue;
                float size=(float)Math.Clamp(9/Math.Sqrt(away+1),.45,1);
                api.Render.Render2DTexturePremultipliedAlpha(text.TextureId,(float)spot.X-text.Width*size/2,api.Render.FrameHeight-(float)spot.Y-text.Height*size/2,text.Width*size,text.Height*size,20);
            }
        }

        public void Dispose()
        {
            Hide();
            api.Event.UnregisterRenderer(this,EnumRenderStage.Ortho);
        }
    }
}
