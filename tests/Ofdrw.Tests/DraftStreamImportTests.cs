using System.Security.Cryptography;
using System.Xml.Linq;
using Ofdrw.Packaging;

internal static class DraftStreamImportTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Draft raw input accepts partial nonseekable reads and preserves ownership and bytes",Sequential),
        ("Draft raw input reads current position and accepts empty binary without XML parsing",Cursor),
        ("Draft raw input IO and invalid stream results preserve old state and reset guard",Failures),
        ("Draft raw input metadata refusal precedes all source reads",Preflight),
        ("Draft raw input caller and hard byte bounds probe only one excess byte",Caps),
        ("Draft raw input replacement credit and shared aggregate budget remain bounded",Aggregate),
        ("Draft raw input callbacks cannot mutate the owner through legacy or nested entry points",Reentry),
        ("Draft stream and span inputs retain identical deterministic ZIP and explicit empty directories",Legacy)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static string Sha(byte[] raw)=>Convert.ToHexString(SHA256.HashData(raw)).ToLowerInvariant();
    static byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Flush(s);return s.ToArray();}
    static void Same(byte[] a,byte[] b)=>Eq(true,a.SequenceEqual(b));
    static void Sequential()
    {
        var b=new OfdPackageBuilder();var r=b.GetMutableDirectory().CreateDirectory("中文");byte[] raw=[0,1,2,255,0,60,38];using var input=new Chunk(raw,1);
        var report=r.PutPartFromStream("载荷.bin",input);Eq(new DraftPartImport("中文/载荷.bin",raw.Length,Sha(raw)),report);Eq(false,input.Disposed);Eq(raw.Length,input.Offset);Same(raw,r.ReadPart("载荷.bin"));raw.AsSpan().Clear();Eq((byte)255,r.ReadPart("载荷.bin")[3]);Eq(false,input.SeekTouched);
        using var package=OfdPackage.Open(new MemoryStream(Bytes(b)));Same(r.ReadPart("载荷.bin"),package.ReadPart("中文/载荷.bin"));Eq(report.Sha256,package.VerifyAllParts().Parts.Single(p=>!p.IsDirectory).Sha256);
    }
    static void Cursor()
    {
        var b=new OfdPackageBuilder();var r=b.GetMutableDirectory();using var input=new MemoryStream(new byte[]{9,8,0,255,3});input.Position=2;var report=r.PutPartFromStream("opaque.xml",input);Eq(5L,input.Position);Same([0,255,3],r.ReadPart("opaque.xml"));Eq(Sha([0,255,3]),report.Sha256);
        using var empty=new Chunk([],1);report=r.PutPartFromStream("empty",empty,0);Eq(0L,report.Bytes);Eq(Sha([]),report.Sha256);Eq(false,empty.Disposed);Same([],r.ReadPart("empty"));
        // Raw is deliberately not an XML parser or content-safety validator.
        Same([0,255,3],r.ReadPart("opaque.xml"));
    }
    static void Failures()
    {
        var b=new OfdPackageBuilder();var r=b.GetMutableDirectory();r.PutPart("target",[7,8]);var before=Bytes(b);
        using var mid=new Chunk([1,2,3,4],1,failAt:2);Refuse<IOException>(()=>r.PutPartFromStream("target",mid));Eq(2,mid.Offset);Eq(false,mid.Disposed);Same(before,Bytes(b));
        using var bad=new InvalidRead();Refuse<InvalidDataException>(()=>r.PutPartFromStream("target",bad));Same(before,Bytes(b));
        var closed=new MemoryStream();closed.Dispose();Refuse<ArgumentException>(()=>r.PutPartFromStream("target",closed));Same(before,Bytes(b));
        using var okay=new Chunk([3],1);r.PutPartFromStream("target",okay);Same([3],r.ReadPart("target"));
    }
    static void Preflight()
    {
        var b=new OfdPackageBuilder().AddPart("dir/child",[7]);var root=b.GetMutableDirectory();var before=Bytes(b);using var spy=new Chunk([1,2,3],1);
        foreach(var name in new[]{"../escape","dir","x/y",".","/x","http:","a\\b","\uD800"})
        {try{root.PutPartFromStream(name,spy);throw new Exception("Expected metadata refusal");}catch(Exception e)when(e is ArgumentException or InvalidDataException){}Eq(0,spy.Offset);Same(before,Bytes(b));}
        Refuse<ArgumentOutOfRangeException>(()=>root.PutPartFromStream("x",spy,-1));Eq(0,spy.Offset);Refuse<ArgumentNullException>(()=>root.PutPartFromStream("x",null!));
        var child=root.GetDirectory("dir");child.RemovePart("child");Refuse<DirectoryNotFoundException>(()=>child.PutPartFromStream("x",spy));Eq(0,spy.Offset);
        var many=new OfdPackageBuilder();for(var i=0;i<10000;i++)many.AddPart(i.ToString(),[]);Refuse<InvalidDataException>(()=>many.GetMutableDirectory().PutPartFromStream("extra",spy));Eq(0,spy.Offset);
    }
    static void Caps()
    {
        var b=new OfdPackageBuilder();var root=b.GetMutableDirectory();root.PutPart("x",[9]);var before=Bytes(b);
        using var over=new Chunk([1,2,3,4,5,6,7],7);Refuse<InvalidDataException>(()=>root.PutPartFromStream("x",over,3));Eq(4,over.Offset);Same(before,Bytes(b));
        using var zero=new Chunk([1,2],2);Refuse<InvalidDataException>(()=>root.PutPartFromStream("x",zero,0));Eq(1,zero.Offset);Same(before,Bytes(b));
        using var exact=new Chunk([1,2,3],2);Eq(3L,root.PutPartFromStream("x",exact,3).Bytes);Same([1,2,3],root.ReadPart("x"));
        using var hard=new Generated(16*1024*1024+10);before=Bytes(b);Refuse<InvalidDataException>(()=>root.PutPartFromStream("x",hard,long.MaxValue));Eq(16*1024*1024+1,hard.Consumed);Same(before,Bytes(b));
    }
    static void Aggregate()
    {
        var b=new OfdPackageBuilder();var data=new byte[16*1024*1024];for(var i=0;i<4;i++)b.AddPart("p"+i,data);var root=b.GetMutableDirectory();using var full=new Generated(16*1024*1024);
        Eq(16*1024*1024L,root.PutPartFromStream("p0",full).Bytes);using var over=new Generated(2);Refuse<InvalidDataException>(()=>root.PutPartFromStream("new",over));Eq(1,over.Consumed);Eq(false,root.Files.Contains("new"));
        using var empty=new Chunk([],1);Eq(0L,root.PutPartFromStream("new",empty).Bytes);Eq(5,root.Files.Count);
    }
    static void Reentry()
    {
        var b=new OfdPackageBuilder();var r=b.GetMutableDirectory();r.PutPart("target",[8]);var before=Bytes(b);
        Action[] callbacks=[()=>b.AddPart("legacy",[1]),()=>b.AddXml("legacy.xml",new(new XElement("x"))),()=>r.CreateDirectory("child"),()=>r.PutPart("target",[2]),()=>r.PutXml("target",new(new XElement("x"))),()=>r.RemovePart("target"),()=>r.PutPartFromStream("nested",new MemoryStream([3]))];
        foreach(var action in callbacks)
        {using var input=new Callback(action);Refuse<InvalidOperationException>(()=>r.PutPartFromStream("target",input));Same(before,Bytes(b));Eq(false,input.Disposed);}
        using var getter=new Getter(()=>r.PutPart("target",[1]));Refuse<InvalidOperationException>(()=>r.PutPartFromStream("target",getter));Same(before,Bytes(b));
        using var broken=new Getter(()=>throw new IOException("CanRead failure"));Refuse<IOException>(()=>r.PutPartFromStream("target",broken));Same(before,Bytes(b));
        using var read=new Callback(()=>Same([8],r.ReadPart("target")));r.PutPartFromStream("target",read);Same([],r.ReadPart("target"));r.PutPart("after",[7]);
    }
    static void Legacy()
    {
        byte[] data=[9,0,8,255,7];var a=new OfdPackageBuilder();var ar=a.GetMutableDirectory();ar.CreateDirectory("Empty").CreateDirectory("Inner");ar.PutPart("raw",data);
        var b=new OfdPackageBuilder();var br=b.GetMutableDirectory();br.CreateDirectory("Empty").CreateDirectory("Inner");using var input=new Chunk(data,2);br.PutPartFromStream("raw",input);Same(Bytes(a),Bytes(b));br.PutPart("raw",[1]);using var again=new Chunk(data,1);br.PutPartFromStream("raw",again);Same(Bytes(a),Bytes(b));
    }
    private class Chunk(byte[] data,int chunk,int failAt=int.MaxValue):Stream
    {
        internal int Offset;internal bool Disposed,SeekTouched;
        public override int Read(byte[] b,int offset,int count){if(Offset>=failAt)throw new IOException("source interrupted");var n=Math.Min(Math.Min(count,chunk),Math.Min(data.Length-Offset,failAt-Offset));data.AsSpan(Offset,n).CopyTo(b.AsSpan(offset,n));Offset+=n;return n;}
        protected override void Dispose(bool disposing){Disposed=true;base.Dispose(disposing);}
        public override bool CanRead=>true;public override bool CanSeek=>false;public override bool CanWrite=>false;
        public override long Length{get{SeekTouched=true;throw new NotSupportedException();}}
        public override long Position{get{SeekTouched=true;throw new NotSupportedException();}set{SeekTouched=true;throw new NotSupportedException();}}
        public override long Seek(long o,SeekOrigin s){SeekTouched=true;throw new NotSupportedException();}public override void SetLength(long n)=>throw new NotSupportedException();public override void Flush()=>throw new NotSupportedException();public override void Write(byte[]b,int o,int n)=>throw new NotSupportedException();
    }
    private sealed class Generated(int bytes):Chunk([],1)
    {
        internal int Consumed;
        public override int Read(byte[] b,int offset,int count){var n=Math.Min(count,bytes-Consumed);b.AsSpan(offset,n).Clear();Consumed+=n;return n;}
    }
    private sealed class InvalidRead():Chunk([],1){public override int Read(byte[] b,int offset,int count)=>count+1;}
    private sealed class Callback(Action action):Chunk([],1){public override int Read(byte[]b,int o,int n){action();return 0;}}
    private sealed class Getter(Action action):Chunk([],1){public override bool CanRead{get{action();return true;}}}
}
