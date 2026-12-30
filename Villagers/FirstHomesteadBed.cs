using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        // #793. The door needs a cutter, but nobody can join until there is
        // a second bed. Put one by the starter camp, outside the building site.
        internal const string FirstCot="bed-hay-head-north";

        bool NeedsFirstCot(Resident worker,IPlayer owner,Register v,Site basket,
            Load missing,IInventory box,Resident[] others)
        {
            if (worker.Read("firstCot")!="" || v.Buildings?.Count(b=>!b.Quit)!=1 ||
                v.History.Count(g=>g.Current(Hour))!=1 || owner.Entity?.Pos.Dimension!=basket.Dimension ||
                !missing.Lacks.ContainsKey("firewood") || !box.Any(s=>Resident.Fells(s,Trade.Worn)) ||
                box.Any(s=>!s.Empty && Handwork.Star(s.Itemstack.Collectible.Code.Path,Handwork.Logs)!=null) ||
                !others.Any(r=>r.Guest && !r.Helpless && r.Pos.Dimension==basket.Dimension &&
                    r.Read("trade").Equals("arborist",StringComparison.OrdinalIgnoreCase) &&
                    r.Pos.SquareDistanceTo(basket.X+.5,basket.Y,basket.Z+.5)<=144)) return false;
            // Include declined beds. A declined offer is no reason to make more.
            return !SettlementScan.Stations(api,v.Centre).Any(s=>s.Entity is BlockEntityBed &&
                Available(v,owner,Place(s.At)));
        }

        // #813. First finish every piece the builder can. If an ordinary
        // visitor is waiting, a spare bed lets the founder continue hiring
        // while the first saw is still missing. This never signs an agreement.
        static bool DoorWaiting(Piece[] left,Stock[] goods)
        {
            if (left is not [{Role:"door"}] || goods is not {Length:8}) return false;
            var wood=goods.Where(s=>s.Code!=null && s.Count>0 && s.Holds==null).ToArray();
            return wood.Any(s=>s.Code.StartsWith("game:log-placed-",StringComparison.Ordinal) &&
                    s.Code.EndsWith("-ud",StringComparison.Ordinal)) &&
                !wood.Any(s=>s.Code.StartsWith("game:door-solid-",StringComparison.Ordinal) ||
                    s.Code.StartsWith("game:saw-",StringComparison.Ordinal) && s.Left>1) &&
                !wood.Where(s=>s.Code.StartsWith("game:plank-",StringComparison.Ordinal))
                    .GroupBy(s=>s.Code).Any(g=>g.Sum(s=>s.Count)>=6);
        }

        static string WaitingForCot(Guest[] waiting,double hour,double day,string ticket,string cottage,
            System.Func<string,bool> settled,string applicant=null)
        {
            if (string.IsNullOrWhiteSpace(cottage) || !double.IsFinite(hour) || !double.IsFinite(day) || day<=0)
                return null;
            string previous="";
            if (ticket!="")
            {
                if (ticket?.Split(' ') is not [var house,var guest,var x,var y,var z,var dim] ||
                    house!=cottage || !Guid.TryParseExact(guest,"N",out _) ||
                    !int.TryParse(x,out _) || !int.TryParse(y,out _) ||
                    !int.TryParse(z,out _) || !int.TryParse(dim,out _)) return null;
                previous=guest;
            }
            if (waiting is not [{Sent:false} visitor] ||
                (visitor.Noticed ? visitor.Person!=applicant : applicant!=null) ||
                !Guid.TryParseExact(visitor.Person,"N",out _) || !double.IsFinite(visitor.Since) || visitor.Since>hour ||
                Arrivals.Leaves(visitor,hour,day) || visitor.Person==previous ||
                previous!="" && !settled(previous)) return null;
            return visitor.Person;
        }

        // #852. Only a specific visitor who answered this cottage's own
        // first notice can enter the same queue as an ordinary guest.
        static string BoardApplicant(Guest[] waiting,Posting[] notices,string house,string built,
            Site board,string training,string answer,bool present)
        {
            if (!present || board is not {Dimension:0} || string.IsNullOrWhiteSpace(house) ||
                built!=$"{house} {board.X} {board.Y} {board.Z} 0" ||
                waiting is not [{Sent:false,Noticed:true,Duty:"potter" or "smith"} visitor] ||
                notices is not [{Count:1,Sex:"",Must:{Length:0},Never:{Length:0}} notice] ||
                !Guid.TryParseExact(visitor.Person,"N",out var identity) || identity==Guid.Empty ||
                !Guid.TryParseExact(notice.Id,"N",out var id) || id==Guid.Empty ||
                visitor.Person!=notice.Applicant || visitor.Duty!=notice.Duty ||
                training!=notice.Duty || answer!=training || !double.IsFinite(visitor.Since) ||
                visitor.Since<0 || !double.IsFinite(notice.Ready) ||
                Math.Abs(notice.Ready-visitor.Since-1)>.001) return null;
            return visitor.Person;
        }

        string CheckBoardGuest(Resident worker,Register v,Building house,Resident[] others,Guest[] waiting)
        {
            if (waiting is not [{Noticed:true} one] || Boards.ToArray() is not [var board] ||
                Hanging!=board || others.Where(r=>r.Read("identity")==one.Person).ToArray() is not [var guest] ||
                !Current(guest) || !guest.Alive || !Ours(guest) || guest.Read("home")!="" ||
                !Settings.Now.Newcomers || v.History.Any(g=>g.Terms.Person==one.Person)) return null;
            var here=Block(board);
            var above=here.UpCopy();
            var map=api.World.BlockAccessor;
            if (map.GetChunkAtBlockPos(above)==null ||
                map.GetBlock(above) is not Vintagestory.GameContent.BlockMultiblock upper ||
                !above.AddCopy(upper.OffsetInv).Equals(here)) return null;
            return BoardApplicant(waiting,Postings,house.Id,worker.Read("firstBoard"),board,
                Duties.Training(guest.Read("trade")),guest.Read("notice"),guest.Guest);
        }

        // A finished decision can remain in pending after the answer expires.
        static bool CotOfferBusy(long now,long deadline,bool sameRevision,bool deciding,bool endorsed) =>
            deciding || sameRevision && now<deadline && endorsed;

        string GuestCot(Resident worker,IPlayer owner,Register v,Site basket,Building house,Plan plan,Piece[] left,
            Stock[] goods,Resident[] others)
        {
            if (!DoorWaiting(left,goods) || v.Buildings?.Count(b=>!b.Quit)!=1 ||
                worker.Asked!=0 || worker.Told || worker.InTalk || worker.Settling || worker.HasDelivery ||
                house.Room || house.Done || house.Razes || string.IsNullOrWhiteSpace(house.Id) ||
                pending is { } offer && CotOfferBusy(Environment.TickCount64,offer.Offer.Deadline,
                    offer.Offer.Revision==v.Revision,!offer.Decision.IsCompleted,
                    offer.Decision.IsCompletedSuccessfully && offer.Decision.Result?.Answer=="endorse") ||
                admitting.Count!=0 || v.History.Any(g=>g.AwaitingReceipt && !g.Released) ||
                v.Home(worker.Read("identity")) is not {Duty:"builder"} home || !home.Places.ContainsValue(basket) ||
                v.Workplaces.Any(w=>w.Person!=house.Person && w.Places.ContainsValue(basket)) ||
                !v.History.Any(g=>g.Current(Hour) && g.Terms is {Duty:"arborist",Bed:{ } bed} &&
                    worker.Read("firstCot")==$"{bed.X} {bed.Y} {bed.Z} {bed.Dimension}" &&
                    Loaded(g.Terms.Person) is {Alive:true} cutter && Current(cutter) && Ours(cutter) &&
                    UsableBed(owner,bed,cutter.InBed ? cutter : null))) return null;
            var player=api.World.PlayerByUid(v.Owner);
            var waiting=Coming.Waiting;
            var invitation=CheckBoardGuest(worker,v,house,others,waiting);
            if (!Founder.Here(player) || player.Entity?.Alive!=true || player.Entity.Pos.Dimension!=basket.Dimension ||
                player.WorldData?.CurrentGameMode!=EnumGameMode.Survival ||
                WaitingForCot(waiting,Hour,Day,worker.Read("guestCot"),house.Id,id=>v.Active(id,Hour)!=null,invitation) is not { } person ||
                others.Where(r=>r.Read("identity")==person).ToArray() is not [var guest] ||
                !guest.Guest || !Around(player,guest) || guest.InTalk || guest.InBed || guest.Assigned ||
                guest.Settling || guest.Helpless || guest.Fights || guest.HasDelivery || guest.MountedOn!=null ||
                guest.Pos.SquareDistanceTo(basket.X+.5,basket.Y,basket.Z+.5)>144 ||
                v.Active(person,Hour)!=null || promised.ContainsKey(person) ||
                ToolChest(v,"saw",owner)!=null ||
                others.Any(r=>r.Carries().Any(s=>Resident.IsTool(s,"saw")))) return null;
            var map=api.World.BlockAccessor;
            if (plan.Pieces.SelectMany(p=>p.Takes()).Any(c=>
                map.GetChunkAtBlockPos(new BlockPos(c.X,c.Y,c.Z,basket.Dimension))==null)) return null;
            return SettlementScan.Stations(api,v.Centre).Any(s=>s.Entity is BlockEntityBed &&
                Available(v,owner,Place(s.At))) ? null : person;
        }

        internal static Piece CampBed(Cell chest,Cell home,System.Func<Cell,bool> safe,
            System.Func<Cell,bool> approach,System.Func<Cell,Cell,Cell,bool> reachable=null,
            System.Func<Piece,bool> clear=null)
        {
            // Leave a clear path at the head, and leave the original bed's
            // neighbours free. Never decide to clear a site for this.
            bool Room(Cell c) => Math.Abs(c.X-home.X)+Math.Abs(c.Z-home.Z)>1 && c!=chest && safe(c);
            return (from dx in Enumerable.Range(-3,7)
                    from dz in Enumerable.Range(-3,7)
                    let head=new Cell(chest.X+dx,chest.Y,chest.Z+dz)
                    where dx*dx+dz*dz is >=2 and <=9 && Room(head)
                    from side in new[]{"south","east","west","north"}
                    let foot=Plan.Beside(head,side)
                    where Room(foot) && Ways.Sides(head).Any(c=>c!=foot && c!=chest && approach(c) &&
                        (reachable==null || reachable(head,foot,c)))
                    let pair=new Piece(head,"bed",side)
                    where clear==null || clear(pair)
                    orderby dx*dx+dz*dz
                    select pair).FirstOrDefault();
        }

        // A finished roof can put the cottage on the map before a saw exists.
        // Protect its entire perimeter and front as before. An unrelated room or
        // any player designation still disqualifies this early outdoor work.
        static bool OnlyCottage(MapBook map,Plan plan)
        {
            if (map==null || plan==null) return false;
            var known=map.Standing.Take(2).ToArray();
            if (known.Length==0) return true;
            if (known.Length!=1 || !ExactCottage(plan,true) && !ExactCottage(plan,false)) return false;
            var (house,room)=known[0];
            if (house.Labelled || house.Gone!=null || room.Gone!=null ||
                house.Rooms.Count!=1 || house.Shape.Rooms.Count!=1 ||
                !ReferenceEquals(house.Shape.Rooms[0],room.Shape)) return false;
            var origin=plan.Corner;
            var inside=from x in Enumerable.Range(1,3) from z in Enumerable.Range(1,3)
                select new Cell(origin.X+x,origin.Y,origin.Z+z);
            return room.Shape.Floor.SetEquals(inside) && room.Floor.SetEquals(room.Shape.Floor);
        }

        static bool LegacyCottage(Plan plan) => ExactCottage(plan,true);

        static bool ExactCottage(Plan plan,bool legacy)
        {
            if (plan.Name!="woodland cottage" || plan.Wide!=5 || plan.Deep!=5) return false;
            var pieces=plan.Pieces.Where(p=>!p.Ground).ToArray();
            int beds=pieces.Count(p=>p.Role=="bed");
            if (beds is not (1 or 2)) return false;
            var old=Plan.Read(Cottage(beds,legacy:legacy));
            for (int turn=0;turn<4;turn++)
            {
                var expected=old.Turned(turn).Moved(plan.Corner);
                if (expected.Pieces.Length==pieces.Length && expected.Pieces.ToHashSet().SetEquals(pieces) &&
                    expected.Floor.ToHashSet().SetEquals(plan.Floor) && expected.Front.SequenceEqual(plan.Front))
                    return true;
            }
            return false;
        }

        // #820. Old drawings place a pillow beside the hearth. Prove the
        // exact enclosure. A missing route alone says nothing about its cause.
        static bool EnclosedPillow(Plan plan,Cell at,System.Func<Cell,string> block,System.Func<Cell,bool> footing)
        {
            if (!LegacyCottage(plan) ||
                plan.Pieces.Where(p=>p.Role=="bed" && p.At==at).ToArray() is not [var bed] ||
                bed.Side is not ("north" or "east" or "south" or "west") ||
                block(at)!="game:bed-hay-head-"+bed.Side) return false;
            var foot=Plan.Beside(at,bed.Side);
            int walls=0,hearth=0;
            foreach (var c in Ways.Sides(at))
            {
                var actual=block(c);
                if (actual==null || footing(c)) return false;
                if (c==foot)
                {
                    if (actual!="game:bed-hay-feet-"+bed.Side) return false;
                    continue;
                }
                if (plan.Pieces.Where(p=>!p.Ground && p.At==c).ToArray() is not [var piece]) return false;
                if (piece.Role=="wall" && actual.StartsWith("game:cob-",StringComparison.Ordinal)) walls++;
                else if (piece.Role=="firepit" && actual=="game:firepit-cold") hearth++;
                else return false;
            }
            return walls==2 && hearth==1;
        }

        bool SealedCottageBed(Register v,IPlayer owner,Plan plan,BlockPos head)
        {
            if (!plan.Pieces.Any(p=>p.Role=="bed" && p.At==new Cell(head.X,head.Y,head.Z))) return false;
            var spot=Place(head);
            if (v.History.Any(g=>!g.Released && g.Terms.Bed==spot) || pending?.Offer.Bed==spot ||
                passed.Contains(spot) || promised.ContainsValue(spot) || cots.ContainsValue(spot) ||
                KeptOut(spot) || ComesDown(v,spot)) return false;
            var world=api.World;
            var map=world.BlockAccessor;
            BlockPos Here(Cell c)=>new(c.X,c.Y,c.Z,head.dimension);
            string Physical(Cell c)
            {
                var p=Here(c);
                if (map.GetChunkAtBlockPos(p)==null || map.GetChunkAtBlockPos(p.UpCopy())==null ||
                    map.GetChunkAtBlockPos(p.DownCopy())==null || KeptOut(Place(p)) ||
                    world.Claims.TestAccess(owner,p,EnumBlockAccessFlags.Use)!=EnumWorldAccessResponse.Granted)
                    return null;
                var code=map.GetBlock(p).Code?.ToString();
                if (code?.StartsWith("game:bed-",StringComparison.Ordinal)==true &&
                    map.GetBlock(p.UpCopy()).Id!=0) return null;
                return code;
            }
            return map.GetBlockEntity(head) is BlockEntityBed {MountedBy:null} &&
                EnclosedPillow(plan,new(head.X,head.Y,head.Z),Physical,c=>Resident.Footing(map,Here(c)));
        }

        bool SetFirstCot(Resident worker,IPlayer owner,Register v,Site basket,Plan plan,ItemSlot slot,string guest,string house)
        {
            if (Lodging(worker)?.Terms.Bed is not { } home || home.Dimension!=basket.Dimension ||
                worker.Pos.SquareDistanceTo(basket.X+.5,basket.Y+.5,basket.Z+.5)>6.25 ||
                Within(v)!=null || !OnlyCottage(Map,plan) || Mines.All.Any() || WallGround.Any()) return false;
            var world=api.World;
            var map=world.BlockAccessor;
            var reserved=plan.Space.Concat(plan.Front).Select(c=>(c.X,c.Z)).ToHashSet();
            BlockPos BlockAt(Cell c) => new(c.X,c.Y,c.Z,basket.Dimension);
            bool Clear(BlockPos p) => map.GetChunkAtBlockPos(p)!=null && !KeptOut(Place(p)) && Resident.MayBreak(world,p,owner) &&
                map.GetBlock(p).Id==0 && map.GetBlock(p,BlockLayersAccess.Fluid).Id==0 && map.GetBlockEntity(p)==null;
            bool Usable(Cell c) => !reserved.Contains((c.X,c.Z)) &&
                SettlementLogic.InBounds(v.Centre,basket.Dimension,c.X,c.Y,c.Z) &&
                Clear(BlockAt(c)) && Clear(BlockAt(c).UpCopy()) && Resident.Footing(map,BlockAt(c));
            System.Func<Cell,bool> open=null;
            System.Func<Cell,Cell,Cell,bool> reachable=null;
            BlockPos[] enclosed=Array.Empty<BlockPos>();
            if (guest!=null)
            {
                var beds=SettlementScan.Stations(api,v.Centre).Where(s=>s.Entity is BlockEntityBed)
                    .Select(s=>s.At.Copy()).ToArray();
                enclosed=beds.Where(p=>SealedCottageBed(v,owner,plan,p)).ToArray();
                var protectedBeds=beds.Except(enclosed).ToArray();
                open=worker.CotAccess(owner,protectedBeds,plan.Front.First(),Block(basket),out reachable);
                if (open==null) return false;
            }
            bool Safe(Cell c)
            {
                if (!Usable(c) || open?.Invoke(c)==false || worker.Pos.SquareDistanceTo(c.X+.5,c.Y,c.Z+.5)>10) return false;
                var p=BlockAt(c);
                if (!Resident.Earth(map.GetBlock(p.DownCopy())) || map.GetBlockEntity(p.DownCopy())!=null) return false;
                BlockSelection obstruction=null;
                EntitySelection nobody=null;
                world.RayTraceForSelection(worker.Pos.XYZ.Add(0,1.25,0),p.ToVec3d().Add(.5,.5,.5),
                    ref obstruction,ref nobody,(pos,block)=>block.CollisionBoxes is { Length:>0 },_=>false);
                return obstruction==null;
            }
            var cot=CampBed(new(basket.X,basket.Y,basket.Z),new(home.X,home.Y,home.Z),Safe,Usable,reachable,worker.CotClear);
            if (cot==null || !worker.CotClear(cot)) return false;
            var source=map.GetBlockEntity(Block(basket));
            if (source is not IBlockEntityContainer container ||
                !ReferenceEquals(container.Inventory,slot.Inventory) ||
                Resident.Storehouse(world,Block(basket),owner) is not {Count:8} stock ||
                !ReferenceEquals(stock,slot.Inventory) || !stock.Any(s=>ReferenceEquals(s,slot)) ||
                !slot.CanTake() || slot.StackSize!=1 || slot.Itemstack?.Collectible.Code.ToString()!=Codes.Full(FirstCot))
                return false;
            // Never omit a route if its owner, permission or physical access changed.
            if (enclosed.Any(p=>!SealedCottageBed(v,owner,plan,p))) return false;
            // Latch before consumption. If the game rejects either half after
            // placement starts, report it and never spend a second bed on retry.
            string key=guest==null ? "firstCot" : "guestCot";
            string target=$"{cot.At.X} {cot.At.Y} {cot.At.Z} {basket.Dimension}";
            worker.Write(key,guest==null ? "placing" : $"placing {house} {guest} {target}");
            // #798. Place marks a pack slot dirty. Here the bed came directly
            // from the basket, whose closed inventory also needs a client update.
            try { worker.LayCampBed(owner,cot,slot); }
            finally { source.MarkDirty(true); }
            var at=Place(BlockAt(cot.At));
            if (!slot.Empty || !Available(v,owner,at)) throw new InvalidOperationException("Check access to the new hay bed.");
            string here=$"{at.X} {at.Y} {at.Z} {at.Dimension}";
            worker.Write(key,guest==null ? here : $"{house} {guest} {here}");
            worker.Write("activity",guest==null ? "Laying a hay bed for the wood cutter" : "Laying a hay bed for a visitor");
            return true;
        }
    }

    public partial class Resident
    {
        // Keep an entire working route to each bed, the entrance and
        // the basket free. Reuse the walker that will use those routes.
        internal System.Func<Cell,bool> CotAccess(IPlayer owner,BlockPos[] places,Cell entry,BlockPos basket,
            out System.Func<Cell,Cell,Cell,bool> reachable)
        {
            reachable=null;
            var routes=Look(owner,Pos.AsBlockPos,places.Append(basket).Append(At(entry))).Ways;
            var leave=new System.Collections.Generic.HashSet<(int,int)>();
            foreach (var target in places.Append(basket))
            {
                if (routes.To(Faces(target)) is not { } path) return null;
                foreach (var stop in path) leave.Add((stop.At.X,stop.At.Z));
            }
            if (routes.To(entry) is not { } door) return null;
            foreach (var stop in door) leave.Add((stop.At.X,stop.At.Z));
            reachable=(head,foot,c)=>Footing(At(c)) && routes.To(c) is { } path &&
                path.All(step=>step.At!=head && step.At!=foot);
            return c=>!leave.Contains((c.X,c.Z));
        }

        internal bool CotClear(Piece bed) => !Taken(bed);
        internal void LayCampBed(IPlayer owner,Piece bed,ItemSlot slot)
        {
            Pos.Yaw=(float)Math.Atan2(bed.At.X+.5-Pos.X,bed.At.Z+.5-Pos.Z);
            Place(owner,bed,slot);
        }
    }
}
