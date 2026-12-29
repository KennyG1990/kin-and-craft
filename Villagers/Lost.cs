using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // Somebody who lives here, as they were when the game last saved them. Entity is the number that the game gave them.
    internal sealed record Kept(long Entity,int X,int Y,int Z,int Dimension,byte[] Body);

    // #260. A world that is opened without this mod throws its villagers away, because the game does not know what they are.
    // The village keeps a copy of everybody who lives there, and brings them back.
    internal sealed partial class Membership
    {
        string PeopleKey => Kept("people");
        const int Settled=5; // How often the village looks, about once a second, before it takes somebody for lost.
        Dictionary<string,Kept> people;
        readonly Dictionary<string,int> missing=new(); // Who has not been seen since the world opened, and how often the village looked.

        Dictionary<string,Kept> People
        {
            get
            {
                if (people!=null) return people;
                Dictionary<string,Kept> saved=null;
                try { if (save.GetData(PeopleKey) is { } raw) saved=JsonSerializer.Deserialize<Dictionary<string,Kept>>(raw); }
                catch (Exception e) { api.Logger.Warning("The copies of the villagers cannot be read: {0}",e.Message); }
                people=saved?.Where(p=>p.Value?.Body is { Length: >0 }).ToDictionary(p=>p.Key,p=>p.Value) ?? new();
                foreach (var id in people.Keys) missing[id]=0;
                return people;
            }
        }

        internal bool LivesHere(string id) => id!="" && Known()?.History.Any(g=>g.Terms.Person==id && !g.Released && (g.AwaitingReceipt || Hour<g.Terms.Ends))==true;

        // Just before the game saves, and when the land that they are on is put away.
        internal void KeepCopy(Resident person)
        {
            string id=person.Read("identity");
            if (!person.Alive || !LivesHere(id)) return;
            using var body=new MemoryStream();
            using (var writer=new BinaryWriter(body)) person.ToBytes(writer,false);
            var at=person.Pos.AsBlockPos;
            People[id]=new(person.EntityId,at.X,at.Y,at.Z,at.dimension,body.ToArray());
            missing.Remove(id);
        }

        internal void KeepCopies()
        {
            foreach (var person in api.World.LoadedEntities.Values.OfType<Resident>().ToArray())
                if (person.Alive) KeepCopy(person);
                else if (person.Read("identity") is { Length: >0 } deadId && LivesHere(deadId))
                {
                    FallenLedger.Record(save.SavegameIdentifier,deadId,person.EntityId,msg=>api.Logger.Warning(msg));
                    ReconcileDead(deadId);
                }
            foreach (var gone in People.Keys.Where(id=>!LivesHere(id)).ToArray()) Forget(gone);
            if (People.Count>0 || save.GetData(PeopleKey)!=null) save.StoreData(PeopleKey,JsonSerializer.SerializeToUtf8Bytes(People));
        }

        void Forget(string id) { People.Remove(id); missing.Remove(id); }

        // The land where they were last is there, and they are not.
        internal void LookForLost()
        {
            if (People.Count==0 || missing.Count==0) return;
            foreach (var id in missing.Keys.ToArray())
            {
                var copy=People[id];
                var loaded=api.World.LoadedEntities.Values.OfType<Resident>().FirstOrDefault(r=>r.Read("identity")==id);
                if (loaded!=null)
                {
                    if (loaded.Alive)
                    {
                        FallenLedger.ClearIfRevived(save.SavegameIdentifier,id,msg=>api.Logger.Warning(msg));
                        missing.Remove(id);
                    }
                    else
                    {
                        FallenLedger.Record(save.SavegameIdentifier,id,loaded.EntityId,msg=>api.Logger.Warning(msg));
                        ReconcileDead(id);
                    }
                    continue;
                }
                if (!LivesHere(id)) { Forget(id); continue; }
                var at=new BlockPos(copy.X,copy.Y,copy.Z,copy.Dimension);
                // Whoever stood at an edge can have been put away with the land beside it.
                bool there=BlockFacing.HORIZONTALS.Select(f=>at.AddCopy(f,Column)).Append(at)
                    .All(p=>api.World.BlockAccessor.GetChunkAtBlockPos(p)!=null);
                if ((missing[id]=there ? missing[id]+1 : 0)<Settled) continue;
                missing.Remove(id);
                // #271. The list of the dead is not part of the world. In an older copy of it they may still be alive, so their land comes first.
                if (FallenLedger.IsFallen(save.SavegameIdentifier,id,msg=>api.Logger.Warning(msg)))
                {
                    api.Logger.Notification("Village: {0} died before the last save and stays gone.",id);
                    ReconcileDead(id);
                    continue;
                }
                try { BringBack(id,copy); }
                catch (Exception e) { api.Logger.Error("A villager was lost while the world was open without this mod, and cannot be brought back: {0}",e); }
            }
        }

        const int Column=32;

        void BringBack(string id,Kept copy)
        {
            Resident Filled(Resident who) { using var reader=new BinaryReader(new MemoryStream(copy.Body)); who.FromBytes(reader,false); return who; }
            var back=Filled(new Resident());
            if (back.Code.Path.StartsWith("child-",StringComparison.Ordinal) || back.Code.Path.StartsWith("baby-",StringComparison.Ordinal)) back=Filled(new Child()); // #285
            if (back.Read("identity")!=id) throw new InvalidDataException("This is somebody else.");
            api.World.SpawnEntity(back);
            if (back.EntityId==0 || !ReferenceEquals(api.World.GetEntityById(back.EntityId),back)) throw new InvalidOperationException("The game did not take them.");
            People[id]=copy with {Entity=back.EntityId};
            api.Logger.Notification("Village: {0} was lost and is back at {1}.",back.GetName(),back.Pos.AsBlockPos);
            if (Listener(Read()) is { } owner)
                Say(owner,$"{back.GetName()} is back. The game had lost them, because this world was open without the villagers mod or because it ended suddenly.");
        }

        // Nobody is there twice. Whoever came into the world last is the right one: the other one was already replaced.
        internal void OnlyOne(Resident person)
        {
            string id=person.Read("identity");
            if (id=="") return;
            if (person.Alive) FallenLedger.ClearIfRevived(save.SavegameIdentifier,id,msg=>api.Logger.Warning(msg));
            if (!People.TryGetValue(id,out var copy)) return;
            missing.Remove(id);
            var others=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=person && r.Alive && r.Read("identity")==id).ToArray();
            bool old=person.EntityId<copy.Entity || others.Any(r=>r.EntityId>person.EntityId);
            if (!old) People[id]=copy with {Entity=person.EntityId};
            foreach (var wrong in old ? new[] {person} : others)
            {
                api.Logger.Warning("Village: {0} was there twice. The older one goes.",wrong.GetName());
                wrong.Write("identity",""); // Whoever goes takes no agreement with them.
                api.World.DespawnEntity(wrong,new EntityDespawnData {Reason=EnumDespawnReason.Removed});
            }
        }
    }
}

namespace VillageSample
{
    public partial class Resident
    {
        internal void NoteFallen()
        {
            if (Api is Vintagestory.API.Server.ICoreServerAPI server && Read("identity") is { Length: >0 } id)
                try
                {
                    FallenLedger.Record(server.WorldManager.SaveGame.SavegameIdentifier,id,EntityId,msg=>server.Logger.Warning(msg));
                    OurVillage?.Died(this);
                }
                catch (Exception e) { server.Logger.Error("Village: {0} died, and the village could not note it. {1}",GetName(),e); }
        }

        public override void OnEntityDespawn(EntityDespawnData despawn)
        {
            if (Api is Vintagestory.API.Server.ICoreServerAPI server && Read("identity") is { Length: >0 } id)
                try
                {
                    if (despawn?.Reason is EnumDespawnReason.Unload or EnumDespawnReason.Disconnect)
                    {
                        if (!Alive) NoteFallen();
                        else OurVillage?.KeepCopy(this);
                    }
                    else NoteFallen(); // Whoever is taken out of the world by a command is gone, and nobody counts them any more.
                }
                catch (Exception e) { server.Logger.Error("Village: {0} left the world, and the village could not note it. {1}",GetName(),e); }
            base.OnEntityDespawn(despawn);
        }
    }
}
