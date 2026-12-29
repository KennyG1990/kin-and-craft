using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace VillageSample
{
    // #707. What changes in a world from the time when this mod had another ID. This part does not know the game, so that the checks can try it.
    internal static class OldNames
    {
        internal const string Was="villagersample", Is="kinandcraft";
        // What those versions kept with a save. The lists are closed, because nothing is kept under the old ID any more.
        static readonly string[] once={"camps","villages","simulation","checkpoint","names"};
        static readonly string[] each={"arrivals","beds","board","day1","doors","empty","families","map","membership","mines","paths","people","stairs","wall"};

        internal static IEnumerable<string> Records(int villages) => once.Concat(from what in each from n in Enumerable.Range(0,Math.Max(1,villages)) select n==0 ? what : what+":"+n);

        // Blocks and items keep their numbers, and only their names change. While both mods were there the new names got numbers of their own, which nothing in the world has.
        internal static Dictionary<int,string> Renamed(Dictionary<int,string> names)
        {
            var old=names.Values.Where(n=>n.StartsWith(Was+":",StringComparison.Ordinal)).Select(Renamed).ToHashSet();
            return names.Where(n=>!old.Contains(n.Value)).ToDictionary(n=>n.Key,n=>Renamed(n.Value));
        }
        internal static string Renamed(string text) => text?.Replace(Was,Is,StringComparison.Ordinal);
        static readonly byte[] mark=Encoding.ASCII.GetBytes(Was);
        internal static bool In(byte[] data) => data.AsSpan().IndexOf(mark)>=0;
        // Only text. What the simulation keeps stays as it is, byte for byte.
        internal static byte[] Renamed(byte[] data) => data.Length>0 && data[0] is (byte)'{' or (byte)'[' or (byte)'"' && In(data) ? Encoding.UTF8.GetBytes(Renamed(Encoding.UTF8.GetString(data))) : data;

        // The files of the simulation. Every world has a folder of its own in there, and one that the older version has used since then comes once more.
        // They are copied, so that a backup of a world still finds the old ones. How many folders came.
        internal static int Bring(string old,string now)
        {
            if (!Directory.Exists(old)) return 0;
            int came=0;
            foreach (string from in Directory.EnumerateDirectories(old).SelectMany(Directory.EnumerateDirectories))
            {
                string to=Path.Combine(now,Path.GetRelativePath(old,from)), part=to+".part";
                if (Directory.Exists(to) && Newest(from)<=Newest(to)) continue;
                if (Directory.Exists(part)) Directory.Delete(part,true); // The server was ended while it copied.
                Directory.CreateDirectory(part);
                foreach (string file in Directory.EnumerateFiles(from,"*",SearchOption.AllDirectories))
                {
                    string at=Path.Combine(part,Path.GetRelativePath(from,file));
                    Directory.CreateDirectory(Path.GetDirectoryName(at));
                    File.Copy(file,at);
                }
                if (Directory.Exists(to)) Directory.Delete(to,true);
                Directory.Move(part,to);
                came++;
            }
            return came;
        }
        static DateTime Newest(string folder) => Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty().Max();
    }
}
