using System.Text;
using VillageSample;

// #707. Worlds from the time when the mod had another ID.
static class OldIdTests
{
    internal static void Run(Action<bool,string> check)
    {
        var names=new Dictionary<int,string> {[1]="game:soil-medium-none",[7]="villagersample:hiringboard-north",[8]="villagersample:hiringboard-east",[9]="villagersamples:stone",[12]="kinandcraft:hiringboard-north"};
        var now=OldNames.Renamed(names);
        check(now[1]=="game:soil-medium-none" && now[7]=="kinandcraft:hiringboard-north" && now[8]=="kinandcraft:hiringboard-east" && now.Count==4 && !now.ContainsKey(12),
            "a block keeps its number under the new ID, and a second number for the same block goes");
        check(now.Values.Distinct().Count()==now.Count,"no two numbers have the same name");
        check(OldNames.Renamed(now).SequenceEqual(now),"another start changes nothing");
        byte[] text=Encoding.UTF8.GetBytes("""{"Board":"villagersample:hiringboard-north","Name":"Bjørn"}"""), data={0,1,2,(byte)'v'};
        check(Encoding.UTF8.GetString(OldNames.Renamed(text))=="""{"Board":"kinandcraft:hiringboard-north","Name":"Bjørn"}""","a record in text gets the new ID and keeps its letters");
        var binary=new byte[] {8,1}.Concat(Encoding.ASCII.GetBytes("villagersample")).ToArray();
        check(OldNames.Renamed(data).SequenceEqual(data) && OldNames.Renamed(binary).SequenceEqual(binary) && OldNames.Renamed(Array.Empty<byte>()).Length==0,"what is not text stays byte for byte");
        var records=OldNames.Records(3).ToArray();
        check(records.Contains("camps") && records.Contains("people") && records.Contains("people:2") && !records.Contains("people:3") && !records.Contains("camps:1") && records.Distinct().Count()==records.Length,"every village has its own records");

        string all=Path.Combine(Path.GetTempPath(),"oldid-"+Guid.NewGuid().ToString("N")), old=Path.Combine(all,"old"), to=Path.Combine(all,"now");
        try
        {
            void Write(string path,string what,int minute) { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path,what); File.SetLastWriteTimeUtc(path,new DateTime(2026,12,26,12,minute,0,DateTimeKind.Utc)); }
            string Read(string world) => File.ReadAllText(Path.Combine(to,"residents",world,"latest.json"));
            check(OldNames.Bring(old,to)==0 && !Directory.Exists(to),"without an older version nothing is copied");
            Write(Path.Combine(old,"residents","A","latest.json"),"a1",1); Write(Path.Combine(old,"residents","B","latest.json"),"b1",1); Write(Path.Combine(old,"residents","A","deep","x.sim"),"x",1);
            check(OldNames.Bring(old,to)==2 && Read("A")=="a1" && Read("B")=="b1" && File.Exists(Path.Combine(to,"residents","A","deep","x.sim")),"the files of every world are copied");
            Write(Path.Combine(to,"residents","A","latest.json"),"a2",5);
            check(OldNames.Bring(old,to)==0 && Read("A")=="a2","a world that has gone on since then keeps its files");
            Write(Path.Combine(old,"residents","B","latest.json"),"b2",9);
            check(OldNames.Bring(old,to)==1 && Read("B")=="b2" && Read("A")=="a2","a world that the older version has used since then comes once more, and only that one");
            Write(Path.Combine(old,"residents","C","latest.json"),"c1",1); Write(Path.Combine(to,"residents","C.part","half"),"",1);
            check(OldNames.Bring(old,to)==1 && Read("C")=="c1" && !Directory.Exists(Path.Combine(to,"residents","C.part")) && !File.Exists(Path.Combine(to,"residents","C","half")),"after a sudden end in the middle it is copied anew");
            check(File.ReadAllText(Path.Combine(old,"residents","A","latest.json"))=="a1","the old files stay");
        }
        finally { if (Directory.Exists(all)) Directory.Delete(all,true); }
    }
}
