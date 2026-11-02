using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class HundredThirteenthTests
{
    internal static readonly(string,Action)[] Cases=
    [
        ("Package import retains opaque parts and explicit empty directories after source disposal",Detached),
        ("Package import rejects every unreferenced CRC and DEFLATE tail failure",Corruption),
        ("Package import refuses nonempty directory payloads and checks empty directory CRC",Directories),
        ("Package import preflights collisions metadata and exact part and total limits",Bounds),
        ("OFD draft import refuses signatures in every document without following targets",Signatures),
        ("OFD draft import checks all document permissions and metadata budgets",Permissions),
        ("OFD draft import preflights root document reference and unique XML byte bounds",MetadataBounds),
        ("Imported unsigned OFD draft preserves pages and supports explicit snapshot changes",ReaderDraft)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Reject(Action action)
    {try{action();}catch(Exception e)when(e is IOException or InvalidDataException or NotSupportedException or ArgumentException or ObjectDisposedException or System.Xml.XmlException){return;}throw new Exception("Expected import refusal");}
    static byte[] Zip(params(string Name,byte[] Bytes)[] rows)
    {
        using var m=new MemoryStream();using(var z=new ZipArchive(m,ZipArchiveMode.Create,true))
            foreach(var row in rows){var e=z.CreateEntry(row.Name,CompressionLevel.Optimal);using var s=e.Open();s.Write(row.Bytes);}
        return m.ToArray();
    }
    static byte[] Bytes(OfdPackageBuilder b){using var m=new MemoryStream();b.Flush(m);return m.ToArray();}
    static OfdPackage Package(byte[] bytes)=>OfdPackage.Open(new MemoryStream(bytes,false));
    static void Detached()
    {
        var opaque=Encoding.UTF8.GetBytes("<!DOCTYPE r SYSTEM 'https://invalid.example/never'><r>中文</r>");
        using var p=Package(Zip(("extra/empty/",[]),("opaque.xml",opaque),("a/b",[0,255]),("empty.bin",[]),("😀",[3])));
        var draft=OfdPackageBuilder.FromPackage(p);p.Dispose();var before=Bytes(draft);
        using var copied=Package(before);Eq(4,copied.Parts.Count);Eq(true,copied.ReadPart("opaque.xml").SequenceEqual(opaque));Eq(true,copied.GetDirectory("extra/empty").IsExplicit);Eq(true,copied.GetDirectory("a").IsExplicit==false);
        draft.GetMutableDirectory("a").PutPart("b",[7]);using var changed=Package(Bytes(draft));Eq((byte)7,changed.ReadPart("a/b")[0]);Eq((byte)0,copied.ReadPart("a/b")[0]);Eq(true,before.SequenceEqual(Bytes(OfdPackageBuilder.FromPackage(copied))));
        Reject(()=>OfdPackageBuilder.FromPackage(p));Reject(()=>OfdPackageBuilder.FromPackage(null!));
    }
    static int Central(byte[] b){for(var i=0;i<=b.Length-46;i++)if(BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(i))==0x02014b50)return i;throw new Exception("No central entry");}
    static void Corruption()
    {
        var b=Zip(("ok",[1]),("unused",[2,3,4]));var cd=Central(b);var second=cd+46+BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(cd+28));
        var local=(int)BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(second+42));BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(second+16),0);BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(local+14),0);
        using var p=Package(b);Reject(()=>OfdPackageBuilder.FromPackage(p));Eq((byte)1,p.ReadPart("ok")[0]);
        var tail=Zip(("unused",new byte[1000]));cd=Central(tail);BinaryPrimitives.WriteUInt32LittleEndian(tail.AsSpan(cd+24),1);BinaryPrimitives.WriteUInt32LittleEndian(tail.AsSpan(22),1);
        // CRC of a single zero. A declared-size-only inflater would accept the prefix.
        BinaryPrimitives.WriteUInt32LittleEndian(tail.AsSpan(cd+16),0xd202ef8d);BinaryPrimitives.WriteUInt32LittleEndian(tail.AsSpan(14),0xd202ef8d);
        using var forged=Package(tail);Reject(()=>OfdPackageBuilder.FromPackage(forged));
    }
    static void Directories()
    {
        using var payload=Package(Zip(("dir/",[1])));Reject(()=>OfdPackageBuilder.FromPackage(payload));
        var empty=Zip(("dir/",[]));var cd=Central(empty);BinaryPrimitives.WriteUInt32LittleEndian(empty.AsSpan(cd+16),1);BinaryPrimitives.WriteUInt32LittleEndian(empty.AsSpan(14),1);
        using var bad=Package(empty);Reject(()=>OfdPackageBuilder.FromPackage(bad));using var good=Package(Zip(("dir/",[])));using var copied=Package(Bytes(OfdPackageBuilder.FromPackage(good)));Eq(true,copied.GetDirectory("dir").IsExplicit);
    }
    static void Bounds()
    {
        using var collision=Package(Zip(("a",[]),("a/b",[])));Reject(()=>OfdPackageBuilder.FromPackage(collision));
        using var deep=Package(Zip((string.Join('/',Enumerable.Repeat("a",33)),[])));Reject(()=>OfdPackageBuilder.FromPackage(deep));
        var large=new byte[16*1024*1024];using var exact=Package(Zip(("part",large)));var draft=OfdPackageBuilder.FromPackage(exact);Eq(large.Length,draft.GetMutableDirectory().ReadPart("part").Length);
        using var oversize=Package(Zip(("part",new byte[large.Length+1])));Reject(()=>OfdPackageBuilder.FromPackage(oversize));
        using var total=Package(Zip(Enumerable.Range(0,4).Select(i=>(i.ToString(),large)).ToArray()));Eq(4,OfdPackageBuilder.FromPackage(total).GetMutableDirectory().Files.Count);
        using var excess=Package(Zip(Enumerable.Range(0,5).Select(i=>(i.ToString(),large)).ToArray()));Reject(()=>OfdPackageBuilder.FromPackage(excess));
    }
    static OfdPackageBuilder Documents(int count=2,OfdPermissions? permissions=null)
    {
        var b=new OfdPackageBuilder();var bodies=Enumerable.Range(0,count).Select(i=>new DocumentBody(new("draft-import"+i),"d"+i+".xml")).ToArray();b.AddXml("OFD.xml",new OfdRoot(bodies).ToXml());
        for(var i=0;i<count;i++)b.AddXml("d"+i+".xml",new OfdDocument(0,new(0,0,30,30),[]){Permissions=i==count-1?permissions:null}.ToXml());
        return b;
    }
    static OfdReader Reader(OfdPackageBuilder b)=>OfdReader.Open(new MemoryStream(Bytes(b),false));
    static void Signatures()
    {
        foreach(var foreign in new[]{false,true})foreach(var duplicate in new[]{false,true})
        {
            var b=Documents();var r=b.GetMutableDirectory();var xml=r.ReadXml("OFD.xml");var body=xml.Root!.Elements(OfdXml.Namespace+"DocBody").Last();var marker=new XElement((foreign?(XNamespace)"urn:foreign":OfdXml.Namespace)+"Signatures","");body.Add(marker);if(duplicate)body.Add(new XElement(marker));r.PutXml("OFD.xml",xml);
            using var reader=Reader(b);Reject(()=>reader.CreatePackageDraft());
        }
        var signed=Documents();var root=signed.GetMutableDirectory();var x=root.ReadXml("OFD.xml");x.Descendants(OfdXml.Namespace+"DocBody").Last().Add(OfdXml.Element("Signatures","never-read-missing.xml"));root.PutXml("OFD.xml",x);using var rr=Reader(signed);try{rr.CreatePackageDraft();throw new Exception("Expected signature refusal");}catch(NotSupportedException e){Eq(true,e.Message.Contains("signatures"));}
    }
    static void Permissions()
    {
        foreach(var p in new[]{new OfdPermissions(edit:false),new OfdPermissions(export:false),new OfdPermissions(validPeriod:new())}){using var r=Reader(Documents(2,p));Reject(()=>r.CreatePackageDraft());}
        using var many=Reader(Documents(129));Reject(()=>many.CreatePackageDraft());
        using var ok=Reader(Documents(2,new()));using var result=Reader(ok.CreatePackageDraft());Eq(2,result.Root.Documents.Count);Eq(true,result.GetPermissions(1)!.IsUnrestricted);
    }
    static void BudgetFailure(OfdPackageBuilder b,string message)
    {using var r=Reader(b);try{r.CreatePackageDraft();throw new Exception("Expected metadata preflight refusal");}catch(InvalidDataException e){Eq(true,e.Message.Contains(message));}}
    static void MetadataBounds()
    {
        var root=Documents(1);var d=root.GetMutableDirectory();var x=d.ReadXml("OFD.xml");x.Root!.Add(new XComment(new string('a',2*1024*1024)));root=new OfdPackageBuilder().AddXml("OFD.xml",x);BudgetFailure(root,"root XML");
        var reference=Documents(1);d=reference.GetMutableDirectory();x=d.ReadXml("OFD.xml");x.Descendants(OfdXml.Namespace+"DocRoot").Single().Value=new string('a',4097);d.PutXml("OFD.xml",x);BudgetFailure(reference,"reference");
        var one=Documents(1);var doc=one.GetMutableDirectory().ReadXml("d0.xml");doc.Root!.Add(new XComment(new string('a',4*1024*1024)));var large=new OfdPackageBuilder().AddPart("OFD.xml",one.GetMutableDirectory().ReadPart("OFD.xml")).AddXml("d0.xml",doc);BudgetFailure(large,"document XML budget");
        var many=Documents(9);var entries=many.GetMutableDirectory();var padded=Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><unused><!--"+new string('a',4*1024*1024-100)+"--></unused>");
        for(var i=0;i<9;i++)entries.PutPart("d"+i+".xml",padded);BudgetFailure(many,"document XML budget");
    }
    static void ReaderDraft()
    {
        var document=new FixedDocumentBuilder(new("package-draft-import"),new(0,0,30,30));document.AddPage();var b=document.BuildPackage();b.GetMutableDirectory().CreateDirectory("Extra").CreateDirectory("Empty");
        using var source=Reader(b);var draft=source.CreatePackageDraft();source.Dispose();var root=draft.GetMutableDirectory();var xml=root.ReadXml("OFD.xml");xml.Descendants(OfdXml.Namespace+"DocInfo").Single().Add(OfdXml.Element("Title","中文导入"));root.PutXml("OFD.xml",xml);
        using var reopened=Reader(draft);Eq("中文导入",reopened.Root.Documents[0].Info.Title);Eq(1,reopened.GetPageCount());using var raw=Package(Bytes(draft));Eq(true,raw.GetDirectory("Extra/Empty").IsExplicit);
    }
}
