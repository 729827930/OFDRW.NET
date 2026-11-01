using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Ofdrw.Packaging;

internal static class HundredSeventhTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("Package integrity reads all parts and reports independent byte digests", Bytes),
        ("Package integrity detects corrupt unreferenced STORED data", Unreferenced),
        ("Package integrity rejects corrupt DEFLATED data without success", Deflated),
        ("Package integrity refuses false declared sizes including prefix CRCs", DeclaredLengths),
        ("Package integrity precharges the aggregate bound before reading entries", Budget),
        ("Package integrity includes empty and nonempty directory payloads", Directories),
        ("Package integrity does not treat XML validity or ZIP CRC as authentication", Scope),
        ("Package integrity is repeatable and refuses a disposed package", Lifetime)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    static string Sha(byte[] value)=>Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
    static MemoryStream Zip((string Name,byte[] Bytes)[] values,CompressionLevel level=CompressionLevel.NoCompression)
    {
        var m=new MemoryStream();using(var zip=new ZipArchive(m,ZipArchiveMode.Create,true))
            foreach(var item in values){var entry=zip.CreateEntry(item.Name,level);using var output=entry.Open();output.Write(item.Bytes);}
        m.Position=0;return m;
    }
    static void Reject(Action action)
    {try{action();}catch(Exception e)when(e is IOException or InvalidDataException or ArgumentException or NotSupportedException or System.Xml.XmlException){return;}throw new Exception("Expected package verification refusal");}
    static MemoryStream Corrupt(CompressionLevel level)
    {
        using var good=Zip([("OFD.xml",Encoding.UTF8.GetBytes("<not-parsed/>")),("unreferenced.bin",Enumerable.Range(0,1000).Select(i=>(byte)i).ToArray())],level);
        var bytes=good.ToArray();var offsets=new List<int>();
        for(var i=0;i+30<bytes.Length;i++)if(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i))==0x04034b50)offsets.Add(i);
        var header=offsets[1];var data=header+30+BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(header+26))+BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(header+28));
        bytes[data+3]^=1;return new(bytes,false);
    }
    static void Bytes()
    {
        var content=Encoding.UTF8.GetBytes("中文\0binary😀");using var zip=Zip([("z",content),("a",[0,1,255]),("empty",[])]);using var p=OfdPackage.Open(zip);var r=p.VerifyAllParts();
        Eq(3,r.Parts.Count);Eq((long)content.Length+3,r.UncompressedBytes);Eq("a,empty,z",string.Join(',',r.Parts.Select(e=>e.Location)));
        Eq(Sha(content),r.Parts[2].Sha256);Eq("00000000",r.Parts[1].Crc32);Eq(Sha([]),r.Parts[1].Sha256);
        Eq(false,r.Parts[2].IsDirectory);Eq(true,((IList<PackagePartIntegrity>)r.Parts).IsReadOnly);
        // CD order may differ from physical local-header order.
        using var ordered=Zip([("z",[1,2]),("a",[4,5,6])]);var raw=ordered.ToArray();var cd=FindCentral(raw);var record=46+BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(cd+28))+BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(cd+30))+BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(cd+32));var end=raw.Length-22;
        var reversed=raw[..cd].Concat(raw[(cd+record)..end]).Concat(raw[cd..(cd+record)]).Concat(raw[end..]).ToArray();using var reverseStream=new MemoryStream(reversed,false);using var reverse=OfdPackage.Open(reverseStream);
        Eq(Sha([1,2]),Sha(reverse.ReadPart("z")));var reverseReport=reverse.VerifyAllParts();Eq(Sha([4,5,6]),reverseReport.Parts.Single(e=>e.Location=="a").Sha256);Eq(Sha([1,2]),reverseReport.Parts.Single(e=>e.Location=="z").Sha256);
    }
    static void Unreferenced()
    {
        using var zip=Corrupt(CompressionLevel.NoCompression);using var p=OfdPackage.Open(zip);
        Eq("<not-parsed/>",Encoding.UTF8.GetString(p.ReadPart("OFD.xml")));Reject(()=>p.VerifyAllParts());
        using var normal=Zip([("good",[1]),("bad",[2])]);var bytes=normal.ToArray();var central=FindCentral(bytes);var second=central+46+BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(central+28));var local=(int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(second+42));BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(local+8),9);BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(second+10),9);
        using var opaque=new MemoryStream(bytes,false);using var lazy=OfdPackage.Open(opaque);Eq(Sha([1]),Sha(lazy.ReadPart("good")));Reject(()=>lazy.ReadPart("bad"));Reject(()=>lazy.VerifyAllParts());
    }
    static void Deflated(){using var zip=Corrupt(CompressionLevel.Optimal);using var p=OfdPackage.Open(zip);Reject(()=>p.VerifyAllParts());}
    static void Budget()
    {
        using var zip=Corrupt(CompressionLevel.NoCompression);using var p=OfdPackage.Open(zip);
        try{p.VerifyAllParts(1);throw new Exception("Expected precharge refusal");}catch(InvalidDataException e){Eq(true,e.Message.Contains("aggregate byte budget"));}
        Reject(()=>p.VerifyAllParts(-1));
        using var zero=Zip([("empty",[])]);using var empty=OfdPackage.Open(zero);Eq(0L,empty.VerifyAllParts(0).UncompressedBytes);
    }
    static void DeclaredLengths()
    {
        var payload=Enumerable.Range(0,1000).Select(i=>(byte)i).ToArray();
        foreach(var level in new[]{CompressionLevel.NoCompression,CompressionLevel.Optimal})foreach(var delta in new[]{-1,1})
        {
            using var good=Zip([("data",payload)],level);var bytes=good.ToArray();var central=0;
            for(var i=0;i+46<=bytes.Length;i++)if(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i))==0x02014b50){central=i;break;}
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(22),(uint)(payload.Length+delta));BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(central+24),(uint)(payload.Length+delta));
            if(delta<0)
            {
                uint crc=uint.MaxValue;foreach(var v in payload.AsSpan(0,payload.Length-1)){crc^=v;for(var i=0;i<8;i++)crc=(crc&1)!=0?0xedb88320u^(crc>>1):crc>>1;}crc=~crc;
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(14),crc);BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(central+16),crc);
            }
            using var input=new MemoryStream(bytes,false);using var package=OfdPackage.Open(input);Reject(()=>package.ReadPart("data"));Reject(()=>package.VerifyAllParts());
        }
        // Validate the new raw extents, not just the inflater result.
        foreach(var damage in new[]{"offset","extent","name","method","encrypted"})
        {
            using var good=Zip([("data",payload)]);var bytes=good.ToArray();var central=FindCentral(bytes);
            switch(damage)
            {
                case "offset":BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(central+42),uint.MaxValue-1);break;
                case "extent":BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(18),100000);BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(central+20),100000);break;
                case "name":bytes[31]^=1;break;
                case "method":BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8),9);BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(central+10),9);break;
                case "encrypted":BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6),1);BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(central+8),1);break;
            }
            Reject(()=>{using var input=new MemoryStream(bytes,false);using var package=OfdPackage.Open(input);package.VerifyAllParts();});
        }
        foreach(var level in new[]{CompressionLevel.NoCompression,CompressionLevel.Optimal})
        {
            using var good=Zip([("data",payload)],level);var bytes=good.ToArray();var central=FindCentral(bytes);var crc=BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(central+16));var compressed=BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(central+20));
            var stream=new MemoryStream();stream.Write(bytes.AsSpan(0,central));var descriptor=new byte[16];BinaryPrimitives.WriteUInt32LittleEndian(descriptor,0x08074b50);BinaryPrimitives.WriteUInt32LittleEndian(descriptor.AsSpan(4),crc);BinaryPrimitives.WriteUInt32LittleEndian(descriptor.AsSpan(8),compressed);BinaryPrimitives.WriteUInt32LittleEndian(descriptor.AsSpan(12),(uint)payload.Length);stream.Write(descriptor);stream.Write(bytes.AsSpan(central));bytes=stream.ToArray();central+=16;
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6),8);BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(central+8),8);Array.Clear(bytes,14,12);BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(bytes.Length-22+16),(uint)central);
            using var input=new MemoryStream(bytes,false);using var package=OfdPackage.Open(input);Eq(Sha(payload),Sha(package.ReadPart("data")));Eq(Sha(payload),package.VerifyAllParts().Parts.Single().Sha256);
        }
    }
    static int FindCentral(byte[] bytes)
    {for(var i=0;i+46<=bytes.Length;i++)if(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i))==0x02014b50)return i;throw new Exception("Fixture central directory missing");}
    static void Directories()
    {
        using var zip=Zip([("directory/",[]),("payload-directory/",[1,2,3]),("directory/file",[4])]);using var p=OfdPackage.Open(zip);var r=p.VerifyAllParts();
        Eq(3,r.Parts.Count);Eq(4L,r.UncompressedBytes);Eq(2,r.Parts.Count(e=>e.IsDirectory));Eq(Sha([1,2,3]),r.Parts.Single(e=>e.Location=="payload-directory/").Sha256);
        Eq(4L,p.VerifyAllParts(4).UncompressedBytes);Reject(()=>p.VerifyAllParts(3));
        using var corrupt=Zip([("data-directory/",[1,2,3])]);var bytes=corrupt.ToArray();var offset=30+BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(26))+BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(28));bytes[offset]^=1;
        using var bad=new MemoryStream(bytes,false);using var other=OfdPackage.Open(bad);Eq(0,other.Parts.Count);Reject(()=>other.VerifyAllParts());
    }
    static void Scope()
    {using var zip=Zip([("OFD.xml",Encoding.UTF8.GetBytes("<!DOCTYPE invalid [")),("opaque.bin",[1,2])]);using var p=OfdPackage.Open(zip);Eq(2,p.VerifyAllParts().Parts.Count);Reject(()=>p.ReadXml("OFD.xml"));}
    static void Lifetime()
    {
        using var zip=Zip([("a",[2])]);var p=OfdPackage.Open(zip);var first=p.VerifyAllParts();var second=p.VerifyAllParts();Eq(first.Parts[0],second.Parts[0]);p.Dispose();
        try{p.VerifyAllParts();}catch(ObjectDisposedException){return;}throw new Exception("Expected disposed package refusal");
    }
}
