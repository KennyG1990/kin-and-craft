using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // Only the game can attest a placement, a loaded entrance, or the remaining parts of a plan.
    internal sealed record ChronicleSite(string Title, int Dimension, int X, int Y, int Z,
        bool Finished, bool Entrance, int Total, int Left, string Supplies, int[][] Cells);
    internal sealed partial class Villages
    {
        // A foreign camp underfoot must not take precedence over the reader's own village.
        internal Membership Library(IServerPlayer reader)
        {
            if (reader?.Entity is not { } e) return null;
            return Founded.Where(v=>v.May(reader,Right.See)).OrderBy(v=>v.Centre.Dimension!=e.Pos.Dimension)
                .ThenBy(v=>Far(v.Centre,e.Pos.X,e.Pos.Z)).FirstOrDefault();
        }
    }

    internal sealed partial class Membership
    {
        // The server's last-viewed bookmark lives in the save, never in a player-supplied packet.
        sealed record Bookmark(string Village,double When,string[] Members,string[] Facts);
        sealed record ObservedCouple(string Mother,string Father,double Since);
        sealed record ChronicleLabels(string Village,Dictionary<string,string> Names,Dictionary<string,double> Seen,ObservedCouple[] Couples=null);

        internal static uint Colours(string village)
        {
            uint seed=2166136261;
            foreach (var c in village) seed=unchecked((seed^c)*16777619);
            return seed;
        }

        // The accepted wall line includes sections for which nobody has an order yet.
        // Survey their shape only. Do not assign workers, create orders or level the land.
        ChronicleSite SurveyWall(WallPart part,IServerPlayer reader)
        {
            var outline=new Building("",part.Name,"",part.At,0,new()) {Drawing=part.Drawing};
            var site=Describe(outline,reader);
            return site==null ? null : site with {Title=$"Planned {part.Name} {part.N+1}",Entrance=false};
        }

        ChronicleSite Describe(Building b,IServerPlayer reader)
        {
            var plan=Standing(b);
            if (plan==null || plan.Pieces.Length==0) return null;
            var door=plan.Pieces.FirstOrDefault(p=>p.Opens);
            var c=door?.At ?? plan.Corner;
            int dimension=b.At.Dimension;
            var map=api.World.BlockAccessor;
            bool nearby=reader.Entity.Pos.Dimension==dimension &&
                Math.Abs(reader.Entity.Pos.X-c.X)<128 && Math.Abs(reader.Entity.Pos.Z-c.Z)<128;
            bool loaded=nearby && plan.Pieces.All(p=>map.GetChunkAtBlockPos(new BlockPos(p.At.X,p.At.Y,p.At.Z,dimension))!=null);
            var missing=loaded ? Resident.Missing(api.World,b,plan) : Array.Empty<Piece>();
            bool entrance=loaded && door!=null && !missing.Contains(door);
            // This is the outstanding bill of materials. Count stock only where the builder
            // can account for a specific store and its crew. Never read an unrelated chest.
            string needs=loaded ? missing.Where(p=>!p.Clears).GroupBy(p=>p.Role).OrderByDescending(g=>g.Count()).Take(8)
                .Select(g=>$"{g.Count()} {g.Key}").ToArray() is { Length: >0 } parts ? string.Join(", ",parts) : missing.Length>0 ? "Site preparation" : ""
                : nearby ? "Land is not loaded" : "Too far away to inspect";
            if (loaded && missing.Length>0 && CreativeConstruction) needs="Creative · no supplies required";
            else if (loaded && missing.Length>0 && !string.IsNullOrEmpty(b.Person) && Loaded(b.Person) is { } builder && (Trunk ?? b.From ?? (builder.OpenOrder is { } job && job.House==b.Id ?
                    job.Places?.GetValueOrDefault("supply") : null)) is { } store &&
                ChestAt(store,reader) is { } chest)
            {
                var shortage=builder.Needing(b,plan,chest).Lacks;
                needs="Short at store: "+(shortage.Count==0 ? "none" :
                    string.Join(", ",shortage.Take(8).Select(g=>$"{g.Value} {g.Key}")));
            }
            return new(Label(plan.Name),dimension,c.X,c.Y,c.Z,b.Done,entrance,plan.Pieces.Length,
                loaded ? missing.Length : -1,needs,missing.Take(256).Select(p=>new[]{p.At.X,p.At.Y,p.At.Z}).ToArray());
        }
    }
}
