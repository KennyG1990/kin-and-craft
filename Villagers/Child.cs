using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #284. A child of the village. The game has the body of a child, with its own movements, and no clothes for it. So a child
    // wears the clothes of the grown-ups, made smaller for each part of the body.
    public class Child : Resident
    {
        public override void OnEntitySpawn()
        {
            if (Api.Side==EnumAppSide.Server && Read("identity")=="")
            {
                Write("identity",Guid.NewGuid().ToString("N"));
                Write("trade","Child");
                Write("activity","Playing");
                Write("name",Code.Path.EndsWith("girl",StringComparison.Ordinal) ? "Lina" : "Jory");
            }
            base.OnEntitySpawn();
        }

        internal override bool Helpless => Code.Path.StartsWith("baby-",StringComparison.Ordinal);

        // It lies in its bed, with the head on the pillow.
        internal void Lie(Site bed,IWorldAccessor world)
        {
            var at=new BlockPos(bed.X,bed.Y,bed.Z,bed.Dimension);
            var block=world.BlockAccessor.GetBlock(at);
            float high=block.GetCollisionBoxes(world.BlockAccessor,at) is { Length: >0 } boxes ? boxes.Max(b=>b.Y2) : .3f;
            var feet=BlockFacing.HORIZONTALS.FirstOrDefault(f=>world.BlockAccessor.GetBlock(at.AddCopy(f)) is BlockBed other && other.Code.Path!=block.Code.Path && other.LastCodePart(1)=="feet");
            var head=(feet?.Opposite ?? BlockFacing.NORTH).Normali;
            Pos.SetPos(bed.X+.5,bed.Y+high,bed.Z+.5);
            Pos.Dimension=bed.Dimension;
            Pos.Yaw=(float)Math.Atan2(-head.X,-head.Z);
        }

        // Before it comes into the world.
        internal void Begin(string id,Sheet sheet,string story)
        {
            Write("identity",id);
            Write("trade","Child");
            Write("activity","Sleeping");
            Write("sheet",sheet.Save());
            Write("story",story);
            WatchedAttributes.SetInt("village:energy",100);
        }

        // #285. Whom they stood beside at work, by the field of it. That is what they may want to become.
        internal Dictionary<string,int> Watched() => Read("watched").Split(',').Select(p=>p.Split('=')).Where(p=>p.Length==2 && int.TryParse(p[1],out _)).ToDictionary(p=>p[0],p=>int.Parse(p[1]));
        internal override void Beside(Resident other)
        {
            if (other is not Child && Needs.Wants=="food") Needs=Needs.Fed();
            if (!other.Assigned || Sheet.Field(other.Read("job")) is not { } field) return;
            var seen=Watched();
            seen[field]=seen.GetValueOrDefault(field)+1;
            Write("watched",string.Join(',',seen.Select(s=>s.Key+"="+s.Value)));
        }

        // #461. How it is doing. Someone who was a child before there were needs begins with everything.
        internal Needs Needs { get => VillageSample.Needs.Of(Read("needs")) ?? VillageSample.Needs.Born; set => Write("needs",value.Save()); }
        internal override void Feel()
        {
            double hour=World.Calendar.TotalHours, since=Attributes.GetDouble(Key+"felt",-1);
            if (since<0 || since>hour) since=hour;
            if (Attributes.HasAttribute(Key+"felt") && hour-since<.04) return;
            Attributes.SetDouble(Key+"felt",hour);
            double gone=Math.Min(1,hour-since); // Nobody knows what was while the land was not loaded.
            bool asleep=Helpless ? Rest.Night(hour,World.Calendar.HoursPerDay,out _)>=0 : InBed;
            var others=World.GetEntitiesAround(Pos.XYZ,6,3,e=>e!=this && e.Alive && e is Resident or EntityPlayer);
            bool Plays(Resident who) => who is Child { Helpless: false, InBed: false } && who.Read("activity") is var does && (does.StartsWith("Playing",StringComparison.Ordinal) || does=="Exploring the village");
            var now=Needs.After(gone,asleep,others.Length>0,!Plays(this) ? 0 : others.OfType<Child>().Any(Plays) ? 2 : 1);
            Needs=now;
            Attributes.SetString(Key+"childhood",Childhood.Of(Attributes.GetString(Key+"childhood")).And(now,gone).Save());
            if (Helpless && (asleep ? "Sleeping" : now.Lacks.Length>0 ? "Crying" : "Looking around") is var does && Read("activity")!=does) Write("activity",does);
        }
        // How they were raised shows in what they are like, once they are grown up.
        internal (string Traits,string Story) Raised(bool mother,bool father)
        {
            var was=Childhood.Of(Attributes.GetString(Key+"childhood"));
            return (was.Raise(Traits(Api),Read("traits"),Read("identity")),(Read("story")+" "+was.Says(mother,father)).Trim());
        }

        // Children do other things than grown-ups in the same places. The game has their movements.
        internal override string Doing(string label) => label switch { "Visiting a villager"=>"Playing", "Strolling the village"=>"Exploring the village", _=>label };
        static readonly string[] games={"balanced-sitfloor","balanced-squattinker","balanced-squatlook","balanced-prance","balanced-1foothop","balanced-2feethop","balanced-idlerestless"};
        internal override string Movement(string wanted) => wanted switch
        {
            "" or "balanced-walk" or "balanced-run" or "balanced-lie"=>wanted,
            "balanced-greet"=>"balanced-2feethop",
            _=>games[(int)((World.ElapsedMilliseconds/15000+EntityId)%games.Length)]
        };

        public override void OnTesselation(ref Shape entityShape,string shapePathForLogging)
        {
            var own=Tailor.Sizes(entityShape);
            base.OnTesselation(ref entityShape,shapePathForLogging);
            if (Shape.TryGet(Api,"game:shapes/entity/humanoid/villager-male.json") is not { } grown) return;
            Tailor.Fit(entityShape,own,Tailor.Sizes(grown));
            Tailor.Hide(entityShape,"FrontShirtTile","BackShirtTile"); // The body has a little shirt of its own, in the colour of the skin.
        }
    }

    public partial class Resident
    {
        // Women have clothes of their own.
        internal bool Woman => this is Child ? Code.Path.EndsWith("girl",StringComparison.Ordinal) : Properties.Attributes["outfitConfigFileName"].AsString("").Contains("female");
        internal virtual void Beside(Resident other) { }
        internal virtual void Feel() { }
        internal virtual string Doing(string label) => label;
        internal virtual string Movement(string wanted) => wanted;

        // Its parents choose a name that nobody else has.
        internal void Christen()
        {
            var list=Api.Assets.Get(new AssetLocation("villagersample","config/villagernames.json")).ToObject<string[]>();
            Write("name",list[TraitList.Draw(Read("identity"),"family-name").Next(list.Length)]);
            OwnName();
            DrawTraits();
        }

        // #285. This is the next body of a child: the same person, in the same place, with everything that they are.
        internal void Follow(Child before,bool grown)
        {
            foreach (var (from,to) in new[] {((TreeAttribute)before.WatchedAttributes,(TreeAttribute)WatchedAttributes),((TreeAttribute)before.Attributes,(TreeAttribute)Attributes)})
                foreach (var (key,value) in from.Where(a=>a.Key.StartsWith(Key,StringComparison.Ordinal)).ToArray()) to[key]=value.Clone();
            foreach (string now in new[] {"ambient","animCode","animAdd","dayAction"}) Write(now,"");
            Write("activity",grown ? "Available for discussion" : "Playing");
            Pos.SetFrom(before.Pos);
            // Out of the bed.
            if (before.Helpless && before.ResolveWalkableTarget(before.Pos.AsBlockPos) is { } floor) Pos.SetPos(floor.X+.5,floor.InternalY,floor.Z+.5);
        }

        // After it came into the world: its trade, and what stays of its looks.
        internal void Dress(Child before)
        {
            if (this is not Child)
            {
                string name=Read("name"), story=Read("story"); int energy=Stat("energy");
                SetTradeProfile(Code.Path["resident-".Length..]);
                Write("name",name); Write("story",story); Stat("energy",energy);
            }
            var stays=this is Child && !before.Helpless ? null : new[] {"skin-face","haircolor"};
            if (before.OutfitSlots is not { } slots || before.OutfitCodes is not { } codes || OutfitSlots is not { } mine || OutfitCodes is not { } worn) return;
            var known=Api.ModLoader.GetModSystem<HumanoidOutfits>().GetConfig(OutfitConfigFileName.ToString()).Variants;
            for (int i=0;i<mine.Length && i<worn.Length;i++)
                if (Array.IndexOf(slots,mine[i]) is >=0 and var at && at<codes.Length && (stays==null || stays.Contains(mine[i])) && (codes[at]=="" || known.ContainsKey(codes[at]))) worn[i]=codes[at];
            OutfitCodes=worn;
        }
    }

    // Everything that hangs on a part of the body is as much smaller as this part is.
    internal static class Tailor
    {
        static IEnumerable<ShapeElement> All(IEnumerable<ShapeElement> parts) => (parts ?? Array.Empty<ShapeElement>()).SelectMany(p=>All(p.Children).Prepend(p));
        internal static Dictionary<string,double[]> Sizes(Shape shape) => All(shape.Elements).GroupBy(p=>p.Name).ToDictionary(g=>g.Key,g=>g.First() is var p ? new[] {0,1,2}.Select(i=>p.To[i]-p.From[i]).ToArray() : null);

        internal static void Hide(Shape shape,params string[] parts)
        {
            foreach (var part in All(shape.Elements).Where(p=>parts.Contains(p.Name))) part.FacesResolved=new ShapeElementFace[6];
        }

        internal static void Fit(Shape shape,IReadOnlyDictionary<string,double[]> own,IReadOnlyDictionary<string,double[]> grown)
        {
            foreach (var part in All(shape.Elements).Where(p=>own.ContainsKey(p.Name) && p.Children!=null).ToArray())
            {
                double[] here=own[part.Name];
                if (!grown.TryGetValue(part.Name,out var there) || there.Any(d=>d<=0)) continue;
                var less=new[] {0,1,2}.Select(i=>here[i]/there[i]).ToArray();
                foreach (var worn in All(part.Children.Where(c=>!own.ContainsKey(c.Name))))
                    foreach (var at in new[] {worn.From,worn.To,worn.RotationOrigin})
                        for (int i=0;i<3 && at!=null;i++) at[i]*=less[i];
            }
        }
    }
}
