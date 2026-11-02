using System.IO.Compression;
using System.Text;
using Ofdrw.Packaging;

internal static class HundredEleventhTests
{
    internal static readonly (string,Action)[] Cases=
    [
        ("Directory views retain explicit/inferred hierarchy and ordinal direct names", Structure),
        ("Directory views normalize references within a strict subtree", Scope),
        ("Directory views read fresh XML and delegate checked raw copy", ReadAndCopy),
        ("Directory views borrow owner lifetime and expose immutable snapshots", Lifetime),
        ("Directory view failures never publish partial indexes or poison flat reads", Invalid),
        ("Directory metadata path and aggregate budgets refuse amplification", Budgets),
        ("Directory metadata is lazy and never certifies opaque payloads", Lazy),
        ("An empty package has a root but no implicit new directories", Empty)
    ];
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Reject(Action action){try{action();}catch(Exception e)when(e is ArgumentException or IOException or InvalidDataException or NotSupportedException or ObjectDisposedException or System.Xml.XmlException){return;}throw new Exception("Expected directory refusal");}
    static MemoryStream Zip(IEnumerable<(string Name,byte[] Data)> rows)
    {var m=new MemoryStream();using(var z=new ZipArchive(m,ZipArchiveMode.Create,true))foreach(var(n,b)in rows){using var o=z.CreateEntry(n,CompressionLevel.NoCompression).Open();o.Write(b);}m.Position=0;return m;}
    static OfdPackage Package()
    {using var z=Zip([("root.bin",[9]),("Doc_0/Pages/P0/Content.xml",Encoding.UTF8.GetBytes("<r>中文</r>")),("Doc_0/Res/image.bin",[1,2]),("Empty/",[])]);return OfdPackage.Open(z);}
    static void Structure()
    {
        using var p=Package();var root=p.GetDirectory();Eq("",root.Name);Eq("",root.Location);Eq("/",root.AbsoluteLocation);Eq(false,root.IsExplicit);Eq("root.bin",string.Join(',',root.Files));Eq("Doc_0,Empty",string.Join(',',root.Directories));
        var d=root.GetDirectory("Doc_0");Eq("Doc_0",d.Name);Eq("/Doc_0",d.AbsoluteLocation);Eq(false,d.IsExplicit);Eq("Pages,Res",string.Join(',',d.Directories));Eq(0,d.Files.Count);Eq("Content.xml",d.GetDirectory("Pages/P0").Files.Single());
        var empty=root.GetDirectory("Empty/./");Eq(true,empty.IsExplicit);Eq(0,empty.Files.Count);Eq(0,empty.Directories.Count);Eq(3,p.Parts.Count);
        foreach(var rows in new (string,byte[])[][]{[("d/",[]),("d/f",[1])],[("d/f",[1]),("d/",[])]})
        {using var z=Zip(rows);using var explicitAndInferred=OfdPackage.Open(z);var v=explicitAndInferred.GetDirectory();Eq("d",v.Directories.Single());Eq(true,v.GetDirectory("d").IsExplicit);Eq("f",v.GetDirectory("d").Files.Single());}

    }
    static void Scope()
    {
        using var p=Package();var d=p.GetDirectory("/Doc_0/");Eq("Doc_0/Res",d.GetDirectory("Pages/../Res").Location);Eq(true,d.ContainsDirectory("/Doc_0/Pages/P0"));Eq(false,d.ContainsDirectory("missing"));Eq(true,d.ContainsFile("Res/image.bin"));Eq(false,d.ContainsFile("res/image.bin"));Eq(false,d.ContainsFile("Res/missing.bin"));
        foreach(var x in new[]{"..","/Doc_00","/Empty","../../root","http://example.invalid/path",new string('x',4097)})Reject(()=>d.GetDirectory(x));
        foreach(var x in new[]{"../root.bin","/root.bin","/Doc_00/root.bin",""})Reject(()=>d.ReadPart(x));
        foreach(var path in new[]{"/Empty","/Doc_00","../root.bin"}){Reject(()=>d.ContainsDirectory(path));Reject(()=>d.ContainsFile(path));}
        Reject(()=>d.GetDirectory("missing"));Eq("Pages,Res",string.Join(',',d.Directories));Eq("Doc_0",p.GetDirectory("Doc_0/./Res/..").Location);
    }
    static void ReadAndCopy()
    {
        using var p=Package();var page=p.GetDirectory("Doc_0/Pages/P0");var a=page.ReadXml("Content.xml");a.Root!.Value="changed";Eq("中文",page.ReadXml("./Content.xml").Root!.Value);
        var res=p.GetDirectory("Doc_0/Res");Eq(true,new byte[]{1,2}.SequenceEqual(res.ReadPart("/Doc_0/Res/image.bin")));Reject(()=>res.ReadPart("image.bin",1));using var output=new MemoryStream();output.WriteByte(77);var report=res.CopyPartTo("image.bin",output,2);Eq("Doc_0/Res/image.bin",report.Location);Eq(true,new byte[]{77,1,2}.SequenceEqual(output.ToArray()));Eq(true,output.CanWrite);
        var path=Path.Combine(Path.GetTempPath(),"ofdrw-directory-"+Guid.NewGuid().ToString("N"));try{res.CopyPartTo("image.bin",path);Eq(true,new byte[]{1,2}.SequenceEqual(File.ReadAllBytes(path)));Reject(()=>res.CopyPartTo("image.bin",path));}finally{if(File.Exists(path))File.Delete(path);}
    }
    static void Lifetime()
    {
        var p=Package();var root=p.GetDirectory();var saved=root.Directories;Eq(true,((IList<string>)saved).IsReadOnly);Reject(()=>((IList<string>)saved)[0]="change");p.Dispose();Eq("Doc_0,Empty",string.Join(',',saved));Eq("/",root.AbsoluteLocation);
        foreach(Action a in new Action[]{()=>_ =root.Files,()=>_ =root.Directories,()=>_ =root.IsExplicit,()=>root.GetDirectory(),()=>root.ContainsDirectory("Empty"),()=>root.ContainsFile("root.bin"),()=>root.ReadPart("root.bin"),()=>p.GetDirectory()})Reject(a);
    }
    static void Invalid()
    {
        foreach(var rows in new (string,byte[])[][]{[("a",[1]),("a/b",[2])],[("a/b",[2]),("a",[1])]})
        {using var z=Zip(rows);using var p=OfdPackage.Open(z);Reject(()=>p.GetDirectory());Reject(()=>p.GetDirectory());Eq((byte)1,p.ReadPart("a")[0]);}
        var deep=string.Join('/',Enumerable.Repeat("d",32))+"/f";using var z2=Zip([(deep,[3])]);using var p2=OfdPackage.Open(z2);Reject(()=>p2.GetDirectory());Reject(()=>p2.GetDirectory());Eq((byte)3,p2.ReadPart(deep)[0]);p2.Dispose();Reject(()=>p2.GetDirectory());
        var allowed=string.Join('/',Enumerable.Repeat("d",31));using var z3=Zip([(allowed+"/f",[4])]);using var p3=OfdPackage.Open(z3);Eq(true,p3.GetDirectory(allowed).ContainsFile("f"));
    }
    static void BudgetCase(IEnumerable<(string Name,byte[] Data)> rows,string fragment,PackageLimits? limits=null)
    {using var z=Zip(rows);using var p=OfdPackage.Open(z,limits);for(var i=0;i<2;i++){try{p.GetDirectory();throw new Exception("Expected directory metadata budget");}catch(InvalidDataException e){Eq(true,e.Message.Contains(fragment));}}}
    static void Budgets()
    {
        BudgetCase([(new string('x',4097),[])],"input-name");
        BudgetCase(Enumerable.Range(0,300).Select(i=>(i.ToString("D5")+new string('a',3995),Array.Empty<byte>())),"input-name");
        BudgetCase(Enumerable.Range(0,500).Select(i=>("x"+i.ToString("D4")+"/"+string.Join('/',Enumerable.Repeat(new string('a',120),15))+"/f",Array.Empty<byte>())),"prefix-work");
        BudgetCase(Enumerable.Range(0,6000).Select(i=>("x"+i+"/a/b/f",Array.Empty<byte>())) ,"node");
        BudgetCase(Enumerable.Range(0,10001).Select(i=>("f"+i,Array.Empty<byte>())),"entry",new(){MaxEntries=10001});
    }
    static void Lazy()
    {
        using var z=Zip([("invalid.xml",Encoding.UTF8.GetBytes("<!DOCTYPE invalid [")),("sub/bad",[1,2,3])]);var a=z.ToArray();var marker=Encoding.UTF8.GetBytes("sub/bad");var at=a.AsSpan().IndexOf(marker);a[at+marker.Length]^=1;using var input=new MemoryStream(a,false);using var p=OfdPackage.Open(input);var root=p.GetDirectory();Eq("invalid.xml",root.Files.Single());Eq(true,root.ContainsFile("sub/bad"));Reject(()=>root.GetDirectory("sub").ReadPart("bad"));Eq("<!DOCTYPE invalid [",Encoding.UTF8.GetString(root.ReadPart("invalid.xml")));Reject(()=>root.ReadXml("invalid.xml"));
    }
    static void Empty()
    {using var z=Zip([]);using var p=OfdPackage.Open(z);var root=p.GetDirectory("/");Eq(0,root.Files.Count);Eq(0,root.Directories.Count);Eq(true,root.ContainsDirectory(""));Eq(false,root.ContainsDirectory("new"));Reject(()=>root.GetDirectory("new"));Eq(0,p.Parts.Count);}
}
