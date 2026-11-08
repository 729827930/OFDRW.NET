using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class PortableArchiveTests
{
    internal static readonly(string,Action)[] Cases=[
        ("PDF content streams use host-independent LF syntax",PdfSyntax),
        ("OFD package archives carry committed-platform Unix central directory metadata",PackageMetadata),
        ("Mutable draft directory entries carry committed-platform Unix modes",DraftMetadata),
        ("Canvas PNG BMP and JPEG archives carry committed-platform Unix metadata",CanvasMetadata)
    ];
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; got {actual}");}
    static void Yes(bool ok){if(!ok)throw new Exception("Expected true; got false");}
    static OfdReader Open(OfdPackageBuilder package){using var stream=new MemoryStream();package.Write(stream);stream.Position=0;return OfdReader.Open(stream);}
    static FixedDocumentBuilder Document()
    {
        var document=new FixedDocumentBuilder(new("portable254"),new(0,0,80,60));
        document.AddPage().AddPath(PathData.Parse("M 10 10 L 60 10 L 60 40 C"),new(0,0,80,60),true,true,new(20,100,180),new(200,120,30));
        return document;
    }
    static void PdfSyntax()
    {
        using var reader=Open(Document().BuildPackage());var pdf=PdfExporter.Build(reader);var raw=Encoding.Latin1.GetString(pdf);
        var contentStreams=0;var position=0;
        while((position=raw.IndexOf("stream\n",position,StringComparison.Ordinal))>=0)
        {
            var start=position+7;var end=raw.IndexOf("\nendstream",start,StringComparison.Ordinal);
            Yes(end>start);var dictionaryStart=raw.LastIndexOf("<<",position,StringComparison.Ordinal);
            Yes(dictionaryStart>=0&&dictionaryStart<position);var dictionary=raw[dictionaryStart..position];
            var bytes=pdf.AsSpan(start,end-start).ToArray();
            position=end+10;
            if(dictionary.Contains("/FlateDecode")){using var input=new MemoryStream(bytes);using var zlib=new ZLibStream(input,CompressionMode.Decompress);using var output=new MemoryStream();zlib.CopyTo(output);bytes=output.ToArray();}
            var ascii=true;foreach(var value in bytes)if(value!=10&&(value<32||value>126)){ascii=false;break;}
            if(ascii&&Encoding.Latin1.GetString(bytes).Contains(" cm",StringComparison.Ordinal))
            {
                contentStreams++;Yes(!bytes.Contains((byte)'\r'));
            }
        }
        Yes(contentStreams>=1);
    }
    static void PackageMetadata()
    {
        var package=Document().BuildPackage();using var stream=new MemoryStream();package.Write(stream);var bytes=stream.ToArray();
        var entries=Central(bytes);Yes(entries.Length>=3);
        foreach(var entry in entries){Eq((ushort)0x0314,entry.MadeBy);Eq(0x81A40000u,entry.ExternalAttributes);}
        using var archive=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read);
        var names=archive.Entries.Select(e=>e.FullName).ToArray();
        Yes(names.Contains("OFD.xml",StringComparer.Ordinal));Yes(archive.GetEntry("OFD.xml")!.Length>0);
        using var reopened=OfdReader.Open(new MemoryStream(bytes,false));Eq(1,reopened.GetPageCount());
        using var control=new MemoryStream();package.Write(control);Eq(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)),Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(control.ToArray())));
    }
    static void DraftMetadata()
    {
        var builder=new OfdPackageBuilder();var root=builder.GetMutableDirectory();
        root.PutPart("a.xml","<r>中文</r>"u8);root.CreateDirectory("中文");root.CreateDirectory("空");
        using var stream=new MemoryStream();builder.Flush(stream);var bytes=stream.ToArray();var entries=Central(bytes);
        Eq(3,entries.Length);
        foreach(var entry in entries)
        {
            Eq((ushort)0x0314,entry.MadeBy);
            Eq(entry.Name.EndsWith('/')?0x41ED0000u:0x81A40000u,entry.ExternalAttributes);
        }
        Yes(entries.Any(e=>e.Name=="中文/")&&entries.Any(e=>e.Name=="空/"));
        using var archive=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read);
        using var part=archive.GetEntry("a.xml")!.Open();using var content=new MemoryStream();part.CopyTo(content);
        Eq("<r>中文</r>",Encoding.UTF8.GetString(content.ToArray()));
    }
    static void CanvasMetadata()
    {
        using var reader=Open(Document().BuildPackage());
        foreach(var write in new Action<Stream>[]{stream=>CanvasPngExporter.WriteArchive(reader,stream),stream=>CanvasBmpExporter.WriteArchive(reader,stream),stream=>CanvasJpegExporter.WriteArchive(reader,stream)})
        {
            using var stream=new MemoryStream();write(stream);var bytes=stream.ToArray();var entries=Central(bytes);
            Yes(entries.Length>=2);
            foreach(var entry in entries){Eq((ushort)0x0314,entry.MadeBy);Eq(0x81A40000u,entry.ExternalAttributes);}
            using var archive=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read);
            using var manifest=archive.GetEntry("manifest.json")!.Open();using var text=new StreamReader(manifest,Encoding.UTF8);
            Yes(text.ReadToEnd().Contains("\"Schema\"",StringComparison.Ordinal));
            using var again=new MemoryStream();write(again);Eq(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)),Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(again.ToArray())));
        }
    }
    static (string Name,ushort MadeBy,ushort Needed,uint ExternalAttributes)[] Central(byte[] archive)
    {
        var span=archive.AsSpan();var end=-1;
        for(var position=span.Length-22;position>=0;position--)if(BinaryPrimitives.ReadUInt32LittleEndian(span[position..])==0x06054B50){end=position;break;}
        if(end<0)throw new Exception("Missing end of central directory.");
        var entries=BinaryPrimitives.ReadUInt16LittleEndian(span[(end+10)..]);var offset=checked((int)BinaryPrimitives.ReadUInt32LittleEndian(span[(end+16)..]));
        var result=new List<(string,ushort,ushort,uint)>(entries);
        for(var index=0;index<entries;index++)
        {
            if(BinaryPrimitives.ReadUInt32LittleEndian(span[offset..])!=0x02014B50)throw new Exception("Malformed central directory entry.");
            var nameLength=BinaryPrimitives.ReadUInt16LittleEndian(span[(offset+28)..]);var extraLength=BinaryPrimitives.ReadUInt16LittleEndian(span[(offset+30)..]);var commentLength=BinaryPrimitives.ReadUInt16LittleEndian(span[(offset+32)..]);
            result.Add((Encoding.UTF8.GetString(span.Slice(offset+46,nameLength)),BinaryPrimitives.ReadUInt16LittleEndian(span[(offset+4)..]),BinaryPrimitives.ReadUInt16LittleEndian(span[(offset+6)..]),BinaryPrimitives.ReadUInt32LittleEndian(span[(offset+38)..])));
            offset+=46+nameLength+extraLength+commentLength;
        }
        return result.ToArray();
    }
}
