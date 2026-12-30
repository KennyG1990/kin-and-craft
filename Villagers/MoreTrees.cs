using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #691. One walk, several trees. For the simulation it is still one step: they gather the wood that they came for, at the tree that the order names.
    public partial class Resident
    {
        const int NextTree=20, Farthest=40, Uphill=8, LongEnough=200; // How far the next tree may stand from the last one. The way home and out again is longer.
        // LongEnough: after so many seconds they go home in any case.

        // The next one close by that they fell as a whole and can walk to. True when they are on their way to it.
        bool GoOn(Execution a,ArboristBatch b,IPlayer owner)
        {
            double hour=World.Calendar.TotalHours;
            if (!b.Goes || b.Spent+a.Time>LongEnough || flight || Rest.Night(hour+1,World.Calendar.HoursPerDay,out _)>=0 || OurVillage is not { } village) return false;
            var map=World.BlockAccessor; var here=Pos.AsBlockPos; string wood=village.WoodWanted;
            int carried=b.Before+b.WoodBlocks, left=b.StartDurability-carried, pack=b.Pack.Skip(1).Count(s=>s.Empty), store=b.Store.Count(s=>s.Empty), things=b.Pack.Skip(1).Count(s=>!s.Empty);
            if (!Trade.Another(carried,1,left,pack,store,things,MaxTrunk)) return false;
            // No further from home than for the first one.
            var others=Villages.Of(Api as Vintagestory.API.Server.ICoreServerAPI)?.Founded.Where(o=>o!=village && o.Centre is { } far && far.Dimension==here.dimension).Select(o=>o.Estate).ToArray() ?? Array.Empty<Estate>(); // What stands there is theirs.
            var wish=village.Zoned; // Trees on land that is kept free stay.
            bool Ours(BlockPos p) => !wish.Kept(p.X,p.Z) && !others.Any(o=>SettlementLogic.InBounds(o,p.dimension,p.X,p.Y,p.Z)) && (village.Alone ? village.Centre is { } c && Math.Max(Math.Abs(p.X-c.X),Math.Abs(p.Z-c.Z))<=Math.Max(Wilds.Afar,village.Estate.Reach+Wilds.Beyond) : SettlementLogic.InBounds(village.Estate,p.dimension,p.X,p.Y,p.Z));
            var taken=((ICoreServerAPI)Api).World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=this && r.Alive).SelectMany(r=>r.HeldPlaces()).ToHashSet();
            // In a thin wood hardly ever two trees stand close together. Far from home it is still shorter to the next one than back and out again.
            int wide=(int)Math.Clamp(b.StorePos.DistanceTo(here)*3/4,NextTree,Farthest);
            return Within(0,NextTree) || wide>NextTree && Within(NextTree,wide);

            // Of the trees that stand further away than one of these and no further than the other.
            bool Within(int from,int to)
            {
                var near=new List<BlockPos>(); var p=here.Copy();
                for (int x=-to;x<=to;x++) for (int z=-to;z<=to;z++)
                {
                    if (from>0 && Math.Max(Math.Abs(x),Math.Abs(z))<=from) continue;
                    for (int y=-Uphill;y<=Uphill;y++)
                        if (Stem(map,p.Set(here.X+x,here.Y+y,here.Z+z)) && Of(p,wood) && Ours(p) && !village.Shunned(p.X,p.Z) && !village.Haunted(p.X,p.Z)) near.Add(p.Copy());
                }
                if (near.Count==0) return false;
                var faces=near.Where(p=>!taken.Contains(p)).OrderBy(p=>p.DistanceTo(here)).Take(8).ToDictionary(p=>p,Faces);
                var ways=Look(owner,here,faces.Keys,200*to).Ways;
                for (int n=0;n<3 && faces.Count>0;n++)
                {
                    if (ways.To(faces.Values.SelectMany(f=>f).ToArray()) is not { } way || way.Count>2*to) return false;
                    var tree=faces.First(t=>t.Value.Contains(way[^1].At)).Key;
                    faces.Remove(tree);
                    if (!Trade.Another(carried,TrunkSize(tree),left,pack,store,things,MaxTrunk)) continue;
                    (BlockPos[] Blocks,int Wood,string Code,bool Built) found;
                    try { found=InspectMarkedTree(owner,tree,b.Pack[0].Itemstack); }
                    catch (InvalidOperationException) { continue; } // They may not fell that one.
                    if (found.Built) continue;
                    b.Was=b.Next; b.Before=carried; b.Trees++; b.Again=true; b.Spent+=a.Time;
                    (b.Next,b.TreeBlocks,b.WoodBlocks,b.BaseCode,b.Built)=(tree,found.Blocks,found.Wood,found.Code,false);
                    b.SpawnedDropIds=new();
                    (a.Site,a.Gate,a.Surveyed,a.Crossings,a.Face,a.Returning,a.Time,b.Last,b.Since)=(tree,null,false,0,null,true,0,0,0);
                    a.Replans=a.Shoves=a.Again=0;
                    Write("unsettled","");
                    Remember(Describe("arborist"));
                    return true;
                }
                return false;
            }
        }

        // What stands in the way of the next tree is no reason to go home without the wood that they have.
        void LeaveIt(ArboristBatch b,string why)
        {
            World.Logger.VerboseDebug("{0} leaves the next tree: {1}",GetName(),why);
            (b.Again,b.Goes,b.WoodBlocks,b.Trees)=(false,false,0,b.Trees-1);
            b.TreeBlocks=Array.Empty<BlockPos>();
            b.Next=b.Was;
        }
    }
}
