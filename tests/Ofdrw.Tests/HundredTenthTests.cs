using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Ofdrw.Packaging;

internal static class HundredTenthTests
{
    internal static readonly (string,Action)[] Cases =
    [
        ("Part copy retains exact selected bytes, aliases and caller stream position", Bytes),
        ("Part copy streams large decoded payload without a full decoded allocation", Streaming),
        ("Part copy verifies corruption and forged prefix before touching target", Corruption),
        ("Part copy precharges quotas and rejects invalid or directory paths", Limits),
        ("Part copy handles legal data descriptors and refuses unsupported methods/encryption", DescriptorsAndMethods),
        ("Part copy path is atomic and never overwrites or creates a parent", Atomic),
        ("Part copy leaves caller-owned failed output open and package reusable", OutputFailure),
        ("Part copy is opaque, selected-only and refuses disposed packages", Scope)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    static void Reject(Action action)
    {try{action();}catch(Exception e)when(e is IOException or InvalidDataException or ArgumentException or NotSupportedException or ObjectDisposedException){return;}throw new Exception("Expected selected-part copy refusal");}
    static string Sha(byte[] data)=>Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    static MemoryStream Zip((string Name,byte[] Bytes)[] parts,CompressionLevel level=CompressionLevel.Optimal)
    {var m=new MemoryStream();using(var z=new ZipArchive(m,ZipArchiveMode.Create,true))foreach(var p in parts){using var o=z.CreateEntry(p.Name,level).Open();o.Write(p.Bytes);}m.Position=0;return m;}
    static int Central(byte[] a){for(var i=0;i+46<=a.Length;i++)if(BinaryPrimitives.ReadUInt32LittleEndian(a.AsSpan(i))==0x02014b50)return i;throw new Exception("Missing fixture directory");}
    static uint Crc(ReadOnlySpan<byte> data){uint c=uint.MaxValue;foreach(var b in data){c^=b;for(var i=0;i<8;i++)c=(c&1)!=0?0xedb88320^(c>>1):c>>1;}return~c;}
    static void Bytes()
    {
        var data=Encoding.UTF8.GetBytes("中文\0😀 source bytes");
        foreach(var level in new[]{CompressionLevel.NoCompression,CompressionLevel.Optimal})
        {
            using var zip=Zip([("资源/中文.bin",data),("empty",[])],level);using var p=OfdPackage.Open(zip);zip.Position=0;zip.WriteByte(0);using var output=new MemoryStream();output.WriteByte(77);
            var a=p.CopyPartTo("/资源/./中文.bin",output,data.Length);Eq("资源/中文.bin",a.Location);Eq((long)data.Length,a.Bytes);Eq(Sha(data),a.Sha256);Eq(Crc(data).ToString("x8"),a.Crc32);Eq(false,a.IsDirectory);Eq(true,output.CanWrite);Eq(true,output.ToArray().SequenceEqual(new byte[]{77}.Concat(data)));
            var b=p.CopyPartTo("资源/中文.bin",output);Eq(a,b);Eq(1L+2*data.Length,output.Length);
            using var empty=new MemoryStream();var e=p.CopyPartTo("empty",empty,0);Eq(0L,e.Bytes);Eq("00000000",e.Crc32);Eq(Sha([]),e.Sha256);
        }
    }
    sealed class CountingSink:Stream
    {
        internal long Total;internal int Largest;internal bool Closed;
        public override bool CanRead=>false;public override bool CanSeek=>false;public override bool CanWrite=>!Closed;
        public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Write(byte[] b,int o,int n){if(n>81920)throw new Exception("Whole-part write is not streaming");Total+=n;Largest=Math.Max(Largest,n);}
        public override void Flush(){}public override int Read(byte[] b,int o,int n)=>throw new NotSupportedException();public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
        protected override void Dispose(bool disposing){Closed=true;base.Dispose(disposing);}
    }
    static void Streaming()
    {
        var data=Enumerable.Range(0,8*1024*1024).Select(i=>(byte)i).ToArray();var expected=Sha(data);using var zip=Zip([("large",data),("warm",[1])]);using var p=OfdPackage.Open(zip);using var warm=new CountingSink();p.CopyPartTo("warm",warm);using var sink=new CountingSink();
        var before=GC.GetAllocatedBytesForCurrentThread();var r=p.CopyPartTo("large",sink);var allocated=GC.GetAllocatedBytesForCurrentThread()-before;
        Eq((long)data.Length,sink.Total);Eq(expected,r.Sha256);Eq(false,sink.Closed);if(allocated>=2*1024*1024)throw new Exception($"Selected copy allocated {allocated} managed bytes for 8 MiB payload");Console.WriteLine("PACKAGE_COPY_ALLOCATION "+System.Text.Json.JsonSerializer.Serialize(new{payloadBytes=data.Length,managedCurrentThreadBytes=allocated,maximumWriteBytes=sink.Largest,nonseekableTarget=true,scope="One copy on this runtime; not process RSS"}));
    }
    static void Corruption()
    {
        var data=Enumerable.Range(0,1000).Select(i=>(byte)i).ToArray();
        foreach(var level in new[]{CompressionLevel.NoCompression,CompressionLevel.Optimal})foreach(var damage in new[]{"payload","prefix"})
        {
            using var good=Zip([("part",data)],level);var a=good.ToArray();var cd=Central(a);
            if(damage=="payload"){var start=30+BinaryPrimitives.ReadUInt16LittleEndian(a.AsSpan(26))+BinaryPrimitives.ReadUInt16LittleEndian(a.AsSpan(28));a[start+3]^=1;}
            else{BinaryPrimitives.WriteUInt32LittleEndian(a.AsSpan(22),999);BinaryPrimitives.WriteUInt32LittleEndian(a.AsSpan(cd+24),999);var crc=Crc(data.AsSpan(0,999));BinaryPrimitives.WriteUInt32LittleEndian(a.AsSpan(14),crc);BinaryPrimitives.WriteUInt32LittleEndian(a.AsSpan(cd+16),crc);}
            using var input=new MemoryStream(a,false);using var p=OfdPackage.Open(input);using var output=new MemoryStream();output.WriteByte(99);Reject(()=>p.CopyPartTo("part",output));Eq(1L,output.Length);Eq((byte)99,output.ToArray()[0]);
            try{p.CopyPartTo("part",output,1);throw new Exception("Expected quota refusal");}catch(InvalidDataException e){Eq(true,e.Message.Contains("before decompression"));}Eq(1L,output.Length);
        }
    }
    static void Limits()
    {
        using var zip=Zip([("part",[1,2,3]),("dir/",[1])]);using var p=OfdPackage.Open(zip);using var sink=new CountingSink();
        foreach(var name in new[]{"missing","dir","../part","http:part","a\\part"})Reject(()=>p.CopyPartTo(name,sink));
        Reject(()=>p.CopyPartTo("part",sink,-1));Reject(()=>p.CopyPartTo("part",sink,2));Eq(0L,sink.Total);
        using var ro=new MemoryStream([],false);Reject(()=>p.CopyPartTo("part",ro));Eq(3L,p.CopyPartTo("part",sink,3).Bytes);
    }
    static void DescriptorsAndMethods()
    {
        var data=Enumerable.Range(0,1000).Select(i=>(byte)i).ToArray();
        foreach(var level in new[]{CompressionLevel.NoCompression,CompressionLevel.Optimal})
        {
            using var good=Zip([("data",data)],level);var a=good.ToArray();var cd=Central(a);var crc=BinaryPrimitives.ReadUInt32LittleEndian(a.AsSpan(cd+16));var compressed=BinaryPrimitives.ReadUInt32LittleEndian(a.AsSpan(cd+20));
            var descriptor=new byte[16];BinaryPrimitives.WriteUInt32LittleEndian(descriptor,0x08074b50);BinaryPrimitives.WriteUInt32LittleEndian(descriptor.AsSpan(4),crc);BinaryPrimitives.WriteUInt32LittleEndian(descriptor.AsSpan(8),compressed);BinaryPrimitives.WriteUInt32LittleEndian(descriptor.AsSpan(12),(uint)data.Length);
            a=a[..cd].Concat(descriptor).Concat(a[cd..]).ToArray();cd+=16;BinaryPrimitives.WriteUInt16LittleEndian(a.AsSpan(6),8);BinaryPrimitives.WriteUInt16LittleEndian(a.AsSpan(cd+8),8);Array.Clear(a,14,12);BinaryPrimitives.WriteUInt32LittleEndian(a.AsSpan(a.Length-22+16),(uint)cd);
            using var input=new MemoryStream(a,false);using var package=OfdPackage.Open(input);using var output=new MemoryStream();Eq(Sha(data),package.CopyPartTo("data",output).Sha256);Eq(true,data.SequenceEqual(output.ToArray()));
        }
        foreach(var kind in new[]{"method","encrypted"})
        {
            using var good=Zip([("data",data)]);var a=good.ToArray();var cd=Central(a);
            if(kind=="method"){BinaryPrimitives.WriteUInt16LittleEndian(a.AsSpan(8),9);BinaryPrimitives.WriteUInt16LittleEndian(a.AsSpan(cd+10),9);}
            else{BinaryPrimitives.WriteUInt16LittleEndian(a.AsSpan(6),1);BinaryPrimitives.WriteUInt16LittleEndian(a.AsSpan(cd+8),1);}
            using var input=new MemoryStream(a,false);using var output=new MemoryStream();output.WriteByte(1);Reject(()=>{using var p=OfdPackage.Open(input);p.CopyPartTo("data",output);});Eq(1L,output.Length);
        }
    }
    static void Atomic()
    {
        var root=Path.Combine(Path.GetTempPath(),"ofdrw-part-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try
        {
            using var zip=Zip([("part",Encoding.UTF8.GetBytes("原始载荷")),("empty",[])]);using var p=OfdPackage.Open(zip);var path=Path.Combine(root,"part.bin");var r=p.CopyPartTo("part",path);Eq(r.Sha256,Sha(File.ReadAllBytes(path)));Reject(()=>p.CopyPartTo("empty",path));Eq(r.Sha256,Sha(File.ReadAllBytes(path)));
            Reject(()=>p.CopyPartTo("part",root));Reject(()=>p.CopyPartTo("part",Path.Combine(root,"missing","part")));Eq(false,Directory.Exists(Path.Combine(root,"missing")));
            var empty=Path.Combine(root,"empty");Eq(0L,p.CopyPartTo("empty",empty,0).Bytes);Eq(0L,new FileInfo(empty).Length);
            using var raw=Zip([("bad",[1,2,3])],CompressionLevel.NoCompression);var a=raw.ToArray();a[31+BinaryPrimitives.ReadUInt16LittleEndian(a.AsSpan(26))]^=1;using var badstream=new MemoryStream(a,false);using var bad=OfdPackage.Open(badstream);var refused=Path.Combine(root,"refused");Reject(()=>bad.CopyPartTo("bad",refused));Eq(false,File.Exists(refused));Eq(0,Directory.GetFiles(root,".ofdrw-part-*.tmp").Length);
        }
        finally{Directory.Delete(root,true);}
    }
    sealed class FailedSink:Stream
    {
        internal bool Closed;internal int Written;
        public override bool CanRead=>false;public override bool CanSeek=>false;public override bool CanWrite=>true;public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Write(byte[] b,int o,int n){Written+=Math.Min(n,128);throw new IOException("Deliberate caller-output failure");}public override void Flush(){}public override int Read(byte[] b,int o,int n)=>throw new NotSupportedException();public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();protected override void Dispose(bool d){Closed=true;base.Dispose(d);}
    }
    static void OutputFailure()
    {using var zip=Zip([("part",new byte[100000])]);using var p=OfdPackage.Open(zip);using var sink=new FailedSink();Reject(()=>p.CopyPartTo("part",sink));Eq(128,sink.Written);Eq(false,sink.Closed);using var ok=new CountingSink();Eq(100000L,p.CopyPartTo("part",ok).Bytes);}
    static void Scope()
    {
        using var zip=Zip([("invalid.xml",Encoding.UTF8.GetBytes("<!DOCTYPE malformed [")),("other",[4,5,6])],CompressionLevel.NoCompression);var a=zip.ToArray();var cd=Central(a);var second=cd+46+BinaryPrimitives.ReadUInt16LittleEndian(a.AsSpan(cd+28));var local=(int)BinaryPrimitives.ReadUInt32LittleEndian(a.AsSpan(second+42));a[local+30+BinaryPrimitives.ReadUInt16LittleEndian(a.AsSpan(local+26))]^=1;
        using var raw=new MemoryStream(a,false);var p=OfdPackage.Open(raw);using var sink=new CountingSink();Eq(Encoding.UTF8.GetByteCount("<!DOCTYPE malformed ["),(int)p.CopyPartTo("invalid.xml",sink).Bytes);Reject(()=>p.CopyPartTo("other",sink));Reject(()=>p.VerifyAllParts());p.Dispose();Reject(()=>p.CopyPartTo("invalid.xml",sink));
    }
}
