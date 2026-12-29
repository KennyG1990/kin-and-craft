using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #159. Who works where. It is saved with the village, next to the beds.
    internal sealed partial class Membership
    {
        // Several villages may stand close together one day. Each of them then counts here.
        internal Dictionary<Site,Workshop.Holder> Others(string person) => Workshop.Others(new[] {Read()},person,at=>
        {
            var p=new BlockPos(at.X,at.Y,at.Z,at.Dimension);
            return api.World.BlockAccessor.GetChunkAtBlockPos(p)!=null && api.World.BlockAccessor.GetBlockEntity(p) is not IBlockEntityContainer;
        });

        static BlockPos At(Workshop w)
        {
            var p=w.Sign().At;
            return new(p.X,w.Duty=="potter" ? p.Y-1 : p.Y,p.Z,p.Dimension); // Players know a pit by its floor.
        }
        string Spot((string Name,Site At) p) => $"{p.Name} at {Location(new(p.At.X,p.At.Y,p.At.Z,p.At.Dimension))}{Called(p.At)}";
        string Sign(Workshop w) => $"{w.Sign().Name} at {Location(At(w))}{Called(w.Sign().At)}";

        // Someone keeps the places that they just worked at, or that the player gave them. Says what is new, or null.
        string Settle(Resident who,string duty,IReadOnlyDictionary<string,Site> places)
        {
            var v=Read();
            var home=Workshop.Of(who.Read("identity"),who.GetName(),duty,places);
            var before=v.Home(home.Person);
            if (before?.Same(home)!=true) Store(v,v.Settle(home));
            if (before==null || before.Duty!=duty || before.Sign()!=home.Sign()) return $"{home.Name} works at the {Sign(home)} from now on.";
            var moved=home.Moved(before).Select(m=>"the "+Spot(m)).ToArray();
            return moved.Length==0 ? null : $"{home.Name} uses {string.Join(" and ",moved)} from now on.";
        }

        // Everyone who is hired for a trade gets a workplace at once, like the bed. It may still lack something.
        void Welcome(Resident who,IPlayer owner,string duty)
        {
            if (!Trade.All.ContainsKey(duty) || Read().Home(who.Read("identity"))?.Duty==duty) return;
            var (places,problem)=who.Settle(duty,owner,Read().Centre,new Chosen());
            string said=$"{who.GetName()} has no workplace yet. {problem}";
            if (places==null && duty=="builder") said=$"{who.GetName()} needs a place to build. Ask them for a house.";
            if (places!=null) said=$"{Settle(who,duty,places)} {problem}";
            Say(owner,said.TrimEnd());
        }

        static void Say(IPlayer owner,string text)
        {
            // Not to the one who stands in for them.
            if (owner?.Entity?.World?.PlayerByUid(owner.PlayerUID) is IServerPlayer there && Founder.Here(there))
                there.SendMessage(GlobalConstants.GeneralChatGroup,text,EnumChatType.Notification);
        }

        Resident Loaded(string person) =>
            api.World.LoadedEntities.Values.OfType<Resident>().FirstOrDefault(r=>r.Alive && r.Read("identity")==person);

        // workplace, workplace <id>, workplace free, workplace free <id>
        string WorkplaceCommand(IPlayer who,Register v,string[] words)
        {
            if (words.Length==1)
                return v.Workplaces is { } all ? string.Join("\n",all.OrderBy(w=>w.Name).ThenBy(w=>w.Duty)
                    .Select(w=>$"{w.Name} ({Duties.Label(w.Duty)}): {string.Join(", ",w.Chests().Select(Spot).Prepend(Sign(w)))}")) : "Nobody has a workplace yet.";
            var look=who.CurrentBlockSelection?.Position;
            if (words[1]=="free")
            {
                var all=v.Workplaces ?? Array.Empty<Workshop>();
                Workshop[] here;
                if (words.Length==3)
                {
                    Require(long.TryParse(words[2],out long whose) && api.World.GetEntityById(whose) is Resident,"That villager is not here now.");
                    here=all.Where(w=>w.Person==((Resident)api.World.GetEntityById(whose)).Read("identity")).ToArray();
                    Require(here.Length==1,"That villager has no workplace.");
                }
                else
                {
                    Require(InBounds(who,v,look),"Look at the workplace within five blocks.");
                    here=all.Where(w=>w.Places.Values.Contains(Place(look))).ToArray();
                    // Where a station is gone, only the ground below it is left. A pit has its floor, or is filled in.
                    if (here.Length==0) here=all.Where(w=>w.Sign().At==Place(look.UpCopy()) || (w.Duty=="potter" && w.Sign().At==Place(look.UpCopy(2)))).ToArray();
                    Require(here.Length>0,"Nobody works there.");
                    Require(here.Length==1,$"{string.Join(" and ",here.Select(w=>w.Name))} share this chest. Use workplace free <entity-id>.");
                }
                Require(Loaded(here[0].Person)?.OpenOrder==null,here[0].Name+" is still working. Wait until the order is finished.");
                Store(v,v.Vacate(here[0].Person));
                return $"The {Sign(here[0])} is free. {here[0].Name} has no workplace now.";
            }
            Require(long.TryParse(words[1],out long id) && words.Length==2,"Use workplace, workplace <entity-id> or workplace free.");
            // The player stands at the workplace. The villager may be anywhere in the village.
            var r=api.World.GetEntityById(id) as Resident;
            Require(Current(r) && ReferenceEquals(Loaded(r.Read("identity")),r),"That villager is not here now.");
            string duty=v.Active(r.Read("identity"),Hour)?.Terms.Duty;
            Require(duty!=null && Trade.All.ContainsKey(duty),r.GetName()+" is not hired for a trade that has a workplace.");
            Require(r.OpenOrder==null && !r.Assigned,r.GetName()+" is still working. Wait until the order is finished.");
            var trade=Trade.All[duty];
            var picked=Pointed(who,r,duty,null);
            var (sign,_,name)=trade.Keeps.First();
            Require(picked.ContainsKey(sign),duty switch
            {
                "builder" => "Select the chest with building materials first.",
                "arborist" => "Select the tool chest first.",
                "potter" => "Select the pit first.",
                _ => $"Look at the {name} where {r.GetName()} will work."
            });
            r.GetUp(); // They look for the way from where they stand.
            var home=v.Home(r.Read("identity"));
            var chosen=Chosen.ForWorkplace(r.GetName(),duty,trade,home,picked,r.Lost);
            var (places,problem)=r.UpdateWorkplace(duty,As(who,v),v.Centre,chosen,picked.ContainsKey("store"));
            // They keep what they have if they cannot use everything that the player chose.
            if (!trade.Keeps.All(o=>!picked.TryGetValue(o.Place,out var at) || places?.GetValueOrDefault(o.Place)==at)) Require(false,problem ?? r.Refused(duty,As(who,v),v.Centre,picked) ?? "That place cannot be used.");
            string said=Settle(r,duty,places) ?? r.GetName()+" keeps this workplace.";
            Deselect(r);
            return $"{said} {problem}".TrimEnd();
        }

        // Where someone has to work: at their own workplace, and at what the player selected or looks at.
        Chosen Pointed(IPlayer who,Resident worker,string duty,Workshop home)
        {
            var trade=Trade.All[duty];
            var chosen=new Chosen(worker.GetName(),home);
            chosen.Release(trade,worker.Lost);
            // After a refused order the selection waits for the same villager. Nobody else gets it.
            string id=worker.Read("identity");
            bool Meant(BlockPos selected,ref string whose)
            {
                if (selected==null || (whose ?? id)!=id) return false;
                whose=id;
                return true;
            }
            worker.Point(duty,who,duty=="potter" && Meant(selectedKiln,ref kilnFor) ? selectedKiln : null,chosen);
            if (Meant(supply,ref supplyFor)) chosen.Pick(trade,trade.Supply,Place(supply));
            if (trade.Stores && Meant(store,ref storeFor)) chosen.Pick(trade,"store",Place(store));
            return chosen;
        }

        // What was selected for this villager is theirs now.
        void Deselect(Resident worker)
        {
            string id=worker.Read("identity");
            if (kilnFor==id) selectedKiln=null;
            if (supplyFor==id) { supply=null; supplySlots=null; }
            if (storeFor==id) { store=null; storeSlots=null; }
        }

        // Once when the station is gone, and once when it is back.
        internal void ReportWorkplace(Resident resident)
        {
            try
            {
                var v=Read();
                string id=resident.Read("identity");
                string Place(Site at)=>Location(new BlockPos(at.X,at.Y,at.Z,at.Dimension));
                var lodging=v?.Active(id,Hour)?.Terms;
                resident.Settled(lodging==null ? "" : v.Id,lodging?.Owner,lodging?.Bed is { } bed ? Place(bed)+Called(bed) : "",
                    v?.Home(id)?.Sign() is { } sign ? $"{sign.Name} at {Place(sign.At)}{Called(sign.At)}" : "");
                resident.Write("goal",lodging==null ? "" : Goal(v));
                ReportNeeds(resident,v);
                if (v?.Home(id) is not { } home || !Current(resident) || v.Active(id,Hour)?.Terms is not { } terms ||
                    terms.Duty!=home.Duty || Listener(v) is not { } owner ||
                    owner.Entity?.Alive!=true || resident.Pos.Dimension!=owner.Entity.Pos.Dimension ||
                    resident.StationGone(home.Duty,home.Sign().At) is not { } gone) return;
                const string key="village:workReport";
                string previous=resident.Attributes.GetString(key,""), incident=Sign(home);
                int change=Notices.Change(previous,incident,gone);
                if (change==0) return;
                Say(owner,$"{resident.GetName()}: "+(change>0 ? $"My {incident} is gone. Please put it back, or give me another workplace." :
                    $"My {incident} is back. I can work there again."));
                resident.Attributes.SetString(key,change>0 ? incident : "");
            }
            catch (Exception ex)
            {
                api.Logger.Warning("Village workplace report unavailable: {0}",ex.GetType().Name);
            }
        }
    }
}
