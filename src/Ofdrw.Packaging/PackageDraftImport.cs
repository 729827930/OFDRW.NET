namespace Ofdrw.Packaging;

public sealed partial class OfdPackage
{
    internal (string Name,long Bytes,bool Directory)[] DraftRecords()
    {
        EnsureOpen();_=GetDirectoryIndex();
        return archive.Entries.Select(e=>(e.FullName,e.Length,e.FullName.EndsWith('/'))).ToArray();
    }
}

public sealed partial class OfdPackageBuilder
{
    /// <summary>Copies every decoded part and explicit empty directory into a private bounded draft.
    /// Checks every payload before returning. The result outlives the source. This is a raw package
    /// operation: no XML/OFD validation, permissions enforcement, signature validity or ZIP metadata
    /// preservation. For OFD use the reader's guarded CreatePackageDraft entry point.
    /// Input ZIP and draft are memory buffered; decoding can read each payload twice.</summary>
    public static OfdPackageBuilder FromPackage(OfdPackage source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var records=source.DraftRecords();var result=new OfdPackageBuilder();long total=0;
        foreach(var record in records)
        {
            if(record.Directory)
            {
                if(record.Bytes!=0)throw new NotSupportedException("Draft import refuses nonempty directory payloads.");
                result.explicitDirectories.Add(record.Name[..^1]);
            }
            else
            {
                if(record.Bytes>DraftPartBytes||record.Bytes>DraftTotalBytes-total)throw new InvalidDataException("Draft import part/aggregate byte budget exceeded.");
                total+=record.Bytes;result.parts.Add(record.Name,[]);
            }
        }
        // Metadata/collisions and all declared byte bounds precede payload reads and copies.
        _=result.DraftIndex();_=source.VerifyAllParts(DraftTotalBytes);
        foreach(var record in records)if(!record.Directory)result.parts[record.Name]=source.ReadPart(record.Name,DraftPartBytes);
        _=result.DraftIndex();return result;
    }
}
