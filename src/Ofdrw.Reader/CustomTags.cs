using Ofdrw.Core;
using Ofdrw.Packaging;

namespace Ofdrw.Reader;

public sealed record CustomTagEntry(OfdCustomTag Metadata,string PartPath,long ByteLength,string? SchemaPartPath,long? SchemaByteLength);

public sealed partial class OfdReader
{
    private readonly Dictionary<int,IReadOnlyList<CustomTagEntry>> customTags=[];
    private readonly HashSet<string> customTagParts=new(StringComparer.Ordinal);
    private int customTagCount;
    private long customTagBytes,customTagReadWork;
    /// <summary>Unsigned metadata only. FileLoc/SchemaLoc resolve relative to the
    /// index, with no external fetch, XSD compilation, XML execution or ID rebinding.</summary>
    public IReadOnlyList<CustomTagEntry> GetCustomTags(int documentIndex=0)
    {
        EnsureOpen();if(Root.Documents.Any(d=>d.Signatures!=null))throw new NotSupportedException("Custom-tag operations on declared signed input are unsupported.");
        var doc=GetDocument(documentIndex);if(customTags.TryGetValue(documentIndex,out var cached))return cached;
        if(doc.CustomTags==null){var empty=Array.AsReadOnly(Array.Empty<CustomTagEntry>());customTags.Add(documentIndex,empty);return empty;}
        var index=PackagePath.Resolve(PackagePath.Directory(GetDocumentPath(documentIndex)),doc.CustomTags);if(GetPartLength(index)>512*1024)throw new InvalidDataException("CustomTags index exceeds512KiB.");
        using var stream=new MemoryStream(ReadPart(index),false);var list=OfdCustomTags.Parse(OfdXml.Load(stream,512*1024,32));if(list.Entries.Count>64-customTagCount)throw new InvalidDataException("Reader aggregate custom tag count exceeds64.");
        var entries=new List<CustomTagEntry>();var paths=new HashSet<string>(StringComparer.Ordinal);long bytes=0;
        (string Path,long Length) Resolve(string location,bool schema)
        {
            var p=PackagePath.Resolve(PackagePath.Directory(index),location);if(new[]{".pfx",".p12",".key",".pem",".cer",".crt",".der"}.Contains(Path.GetExtension(p).ToLowerInvariant()))throw new NotSupportedException("Certificate/key-named custom XML parts are unsupported.");var length=GetPartLength(p);if(length<=0||length>(schema?256*1024:2*1024*1024))throw new InvalidDataException("Custom XML part size outside supported budget.");
            if(!customTagParts.Contains(p)&&paths.Add(p)){bytes+=length;if(bytes>16*1024*1024-customTagBytes)throw new InvalidDataException("Reader distinct custom XML total exceeds16MiB.");}return(p,length);
        }
        foreach(var item in list.Entries)
        {
            var data=Resolve(item.FileLocation,false);var schema=item.SchemaLocation==null?((string Path,long Length)?)null:Resolve(item.SchemaLocation,true);
            entries.Add(new(item,data.Path,data.Length,schema?.Path,schema?.Length));
        }
        customTagCount+=entries.Count;customTagBytes+=bytes;customTagParts.UnionWith(paths);var result=entries.AsReadOnly();customTags.Add(documentIndex,result);return result;
    }
    /// <summary>One-based entry number; returns original XML bytes after CRC and
    /// bounded secure XML validation. Schema=true returns optional raw schema XML.</summary>
    public byte[] ReadCustomTag(int entryNumber,int documentIndex=0,bool schema=false)
    {
        RequireUnrestrictedPermissions(documentIndex,"Custom XML extraction");var entries=GetCustomTags(documentIndex);if(entryNumber<1||entryNumber>entries.Count)throw new ArgumentOutOfRangeException(nameof(entryNumber));var e=entries[entryNumber-1];var p=schema?e.SchemaPartPath:e.PartPath;var size=schema?e.SchemaByteLength:e.ByteLength;
        if(p==null||size==null)throw new NotSupportedException("This custom tag has no schema part.");if(size>64*1024*1024-customTagReadWork)throw new InvalidDataException("Custom XML cumulative read-work exceeds64MiB.");customTagReadWork+=size.Value;
        var bytes=ReadPart(p,schema?256*1024:2*1024*1024);_=CustomTagContent.ValidateXml(bytes,schema);return bytes;
    }
}
