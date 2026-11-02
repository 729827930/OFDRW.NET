using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Packaging;

internal static class HundredTwelfthTests
{
    internal static readonly (string,Action)[] Cases=
    [
        ("Mutable draft scopes create explicit directories and snapshot binary data", Scopes),
        ("Mutable draft candidate failures preserve files and explicit directories", AtomicMutations),
        ("Flush preserves empty ZIP directories while legacy Write remains file-only", DirectoryFlush),
        ("Draft XML snapshots reject DTD depth and character amplification before commit", XmlSnapshots),
        ("Draft stream Flush ownership and partial I/O failure are explicit", Streams),
        ("Draft file Flush protects targets and removes only its temporary file", Files),
        ("Mutable draft revalidates legacy AddPart state and aggregate byte limits", LegacyValidation),
        ("Mutable draft path node and entry budgets refuse without publishing state", MetadataLimits)
    ];
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Reject(Action action){try{action();}catch(Exception e)when(e is ArgumentException or IOException or InvalidDataException or NotSupportedException or System.Xml.XmlException){return;}throw new Exception("Expected draft refusal");}
    static byte[] Bytes(OfdPackageBuilder b,bool legacy=false){using var s=new MemoryStream();if(legacy)b.Write(s);else b.Flush(s);return s.ToArray();}
    static void Scopes()
    {
        var b=new OfdPackageBuilder();var root=b.GetMutableDirectory();var d=root.CreateDirectory("Doc_0");var res=d.CreateDirectory("Res");byte[] data=[1,2];res.PutPart("image.bin",data);data[0]=99;var read=res.ReadPart("image.bin");read[1]=99;Eq(true,new byte[]{1,2}.SequenceEqual(res.ReadPart("image.bin")));
        var saved=res.Files;res.PutPart("second.bin",[]);Eq("image.bin",saved.Single());Eq(true,((IList<string>)saved).IsReadOnly);res.PutPart("image.bin",[9]);Eq((byte)9,res.ReadPart("image.bin")[0]);
        Eq("Doc_0/Res",d.GetDirectory("Res/./").Location);Eq("Doc_0",d.Name);Eq("/Doc_0/Res",res.AbsoluteLocation);
        foreach(var p in new[]{"../Other","/Doc_00","/","../../escape","x:"})Reject(()=>d.GetDirectory(p));foreach(var p in new[]{"../x","a/b",".","..","/absolute","http:","a\\b","\uD800","\uDC00"})Reject(()=>res.PutPart(p,[7]));
        Eq(true,res.RemovePart("image.bin"));Eq(false,res.RemovePart("image.bin"));Eq("second.bin",res.Files.Single());
    }
    static void AtomicMutations()
    {
        var b=new OfdPackageBuilder().AddPart("a/file",[3]);var root=b.GetMutableDirectory();var before=Bytes(b);
        Reject(()=>root.PutPart("a",[8]));Reject(()=>root.GetDirectory("a").CreateDirectory("file"));Eq(true,before.SequenceEqual(Bytes(b)));
    }
    static void DirectoryFlush()
    {
        var b=new OfdPackageBuilder();var r=b.GetMutableDirectory();r.CreateDirectory("Empty").CreateDirectory("Inner");r.PutPart("part",[1]);var first=Bytes(b);Eq(true,first.SequenceEqual(Bytes(b)));
        using var current=OfdPackage.Open(new MemoryStream(first));Eq(true,current.GetDirectory("Empty/Inner").IsExplicit);Eq("Empty",current.GetDirectory().Directories.Single());
        using var legacy=OfdPackage.Open(new MemoryStream(Bytes(b,true)));Eq(0,legacy.GetDirectory().Directories.Count);Eq("part",legacy.Parts.Single());
        var inferred=new OfdPackageBuilder().AddPart("inferred/only",[1]);var d=inferred.GetMutableDirectory("inferred");Eq(true,d.RemovePart("only"));Reject(()=>_=d.Files);Eq("inferred",d.Location);Eq(0,inferred.GetMutableDirectory().Directories.Count);
    }
    static void XmlSnapshots()
    {
        var b=new OfdPackageBuilder();var r=b.GetMutableDirectory();var x=XDocument.Parse("<r>中文&#13;文本</r>");r.PutXml("x.xml",x);x.Root!.Value="changed";Eq("中文\r文本",r.ReadXml("x.xml").Root!.Value);var y=r.ReadXml("x.xml");y.Root!.Value="other";Eq("中文\r文本",r.ReadXml("x.xml").Root!.Value);
        var before=Bytes(b);Reject(()=>r.PutXml("x.xml",new XDocument(new XDocumentType("r",null,null,"<!ENTITY x 'bad'>"),new XElement("r"))));
        var deep=new XElement("r");var next=deep;for(var i=0;i<260;i++){var n=new XElement("n");next.Add(n);next=n;}Reject(()=>r.PutXml("x.xml",new XDocument(deep)));
        Reject(()=>r.PutXml("x.xml",new XDocument(new XElement("r",new string('x',4*1024*1024+1)))));Eq(true,before.SequenceEqual(Bytes(b)));
        Reject(()=>r.PutXml("x.xml",new XDocument(new XElement("r","\uD800"))));Eq(true,before.SequenceEqual(Bytes(b)));
    }
    static void Streams()
    {
        var b=new OfdPackageBuilder();b.GetMutableDirectory().PutPart("x",[1]);var m=new MemoryStream();b.Flush(m);Eq(true,m.CanWrite);var closed=new MemoryStream();b.Flush(closed,false);Eq(false,closed.CanWrite);
        using var target=new Failing();Reject(()=>b.Flush(target));Eq(true,target.Written>0);Eq(true,target.CanWrite);using var check=OfdPackage.Open(new MemoryStream(Bytes(b)));Eq((byte)1,check.ReadPart("x")[0]);
    }
    static void Files()
    {
        var dir=Path.Combine(Path.GetTempPath(),"ofdrw-draft-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try{var p=Path.Combine(dir,"new.zip");var b=new OfdPackageBuilder();b.GetMutableDirectory().PutPart("x",[1]);Reject(()=>b.Flush(Path.Combine(dir,"missing","out.zip")));Reject(()=>b.Flush(dir));Eq(0,Directory.GetFiles(dir).Length);b.Flush(p);var before=File.ReadAllBytes(p);b.GetMutableDirectory().PutPart("x",[2]);Reject(()=>b.Flush(p));Eq(true,before.SequenceEqual(File.ReadAllBytes(p)));Eq(1,Directory.GetFiles(dir).Length);b.Flush(p,true);using var z=OfdPackage.Open(p);Eq((byte)2,z.ReadPart("x")[0]);}
        finally{Directory.Delete(dir,true);}
    }
    static void LegacyValidation()
    {
        var b=new OfdPackageBuilder();var r=b.GetMutableDirectory();b.AddPart("x/a",[1]);Eq("x",r.Directories.Single());b.AddPart("x",[2]);Reject(()=>_=r.Files);using var flat=OfdPackage.Open(new MemoryStream(Bytes(b,true)));Eq((byte)2,flat.ReadPart("x")[0]);Reject(()=>b.Flush(new MemoryStream()));
        var large=new OfdPackageBuilder().AddPart("x",new byte[16*1024*1024+1]);Reject(()=>large.GetMutableDirectory());
        var aggregate=new OfdPackageBuilder();var data=new byte[16*1024*1024];for(var i=0;i<5;i++)aggregate.AddPart("p"+i,data);Reject(()=>aggregate.GetMutableDirectory());
    }
    static void MetadataLimits()
    {
        var b=new OfdPackageBuilder();for(var i=0;i<10001;i++)b.AddPart("p"+i,[]);Reject(()=>b.GetMutableDirectory());
        var deep=new OfdPackageBuilder().AddPart(string.Join('/',Enumerable.Repeat("a",33)),[]);Reject(()=>deep.GetMutableDirectory());
        var nodes=new OfdPackageBuilder();for(var i=0;i<550;i++)nodes.AddPart(string.Join('/',Enumerable.Range(0,32).Select(n=>n==0?i.ToString():"a")),[]);Reject(()=>nodes.GetMutableDirectory());
        var good=new OfdPackageBuilder();var r=good.GetMutableDirectory();r.PutPart("x",[1]);var before=Bytes(good);Reject(()=>r.PutPart(new string('x',4097),[1]));Reject(()=>r.PutPart("x",new byte[16*1024*1024+1]));Eq(true,before.SequenceEqual(Bytes(good)));
    }
    private sealed class Failing:Stream
    {
        internal long Written;public override void Write(byte[] b,int o,int n)=>Write(b.AsSpan(o,n));public override void Write(ReadOnlySpan<byte>b){var accepted=(int)Math.Min(b.Length,Math.Max(0,12-Written));Written+=accepted;if(accepted!=b.Length)throw new IOException("target failure");}
        public override void Flush(){}public override bool CanRead=>false;public override bool CanSeek=>false;public override bool CanWrite=>true;public override long Length=>Written;public override long Position{get=>Written;set=>throw new NotSupportedException();}
        public override int Read(byte[]b,int o,int n)=>throw new NotSupportedException();public override long Seek(long o,SeekOrigin so)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}
