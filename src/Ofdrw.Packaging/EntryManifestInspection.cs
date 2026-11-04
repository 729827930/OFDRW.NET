using Ofdrw.Core;

namespace Ofdrw.Packaging;

public sealed record EntryManifestInspectionLimits(int MaxParts=10000,int MaxManifestBytes=512*1024,
    int MaxNameCharacters=1024*1024,int MaxIssues=1024,long MaxWork=4*1024*1024,long MaxOutputReservationBytes=4*1024*1024);
public sealed record EntryManifestDuplicate(string Value,int FirstEntry,int RepeatedEntry);
public sealed record EntryManifestInspectionUsage(long Work,long ReservedOutputBytes);
/// <summary>Untrusted manifest/name-set diagnostics. Matches is never cryptographic validity.
/// Missing checks and ambiguous declaration diagnostics extend upstream's extra-file-only check.</summary>
public sealed record EntryManifestInspection(bool ManifestPresent,OfdEntryManifest? Manifest,int ActualFileCount,
    string? SignaturePartLocation,bool? SignaturePartPresent,IReadOnlyList<string> MissingDeclaredParts,
    IReadOnlyList<string> UnexpectedParts,IReadOnlyList<EntryManifestDuplicate> DuplicateIds,
    IReadOnlyList<EntryManifestDuplicate> DuplicateFileLocations,EntryManifestInspectionUsage Usage)
{
    public bool DeclaredFileSetMatches=>ManifestPresent&&SignaturePartPresent==true&&MissingDeclaredParts.Count==0&&UnexpectedParts.Count==0&&DuplicateIds.Count==0&&DuplicateFileLocations.Count==0;
    public string CryptographicSignatureStatus=>"NOT_VERIFIED";
    public bool OtherPayloadsRead=>false;
    public bool OFDConformanceChecked=>false;
    public bool ManifestPayloadCrcChecked=>ManifestPresent;
}

public sealed partial class OfdPackage
{
    /// <summary>Read only fixed OFDEntries.xml plus ZIP metadata. No extraction, SignedValue,
    /// certificate, key, other payload access or external resolution. Relative/rooted canonical
    /// package locations only; do not collapse dot segments, repeated slashes, case or Unicode.
    /// FileList/duplicate/missing results retain declaration order; unexpected files retain
    /// central-directory order. ZIP directory records are not files. Per-call counters are
    /// processing/output reservations, not CPU/RSS limits. Original ZIP input remains cached.</summary>
    public EntryManifestInspection InspectEntryManifest(EntryManifestInspectionLimits? limits=null)
    {
        EnsureOpen();var l=limits??new();
        if(l.MaxParts is<1 or>10000||l.MaxManifestBytes is<1 or>512*1024||l.MaxNameCharacters is<1 or>1024*1024||l.MaxIssues is<1 or>1024||l.MaxWork is<1 or>4*1024*1024||l.MaxOutputReservationBytes is<1 or>4*1024*1024)throw new ArgumentOutOfRangeException(nameof(limits));
        long work=0,reserved=0;var issues=0;
        void Charge(long n){if(n<0||n>l.MaxWork-work)throw new InvalidDataException("Entry manifest inspection work budget exceeded.");work+=n;}
        void Reserve(long n){if(n<0||n>l.MaxOutputReservationBytes-reserved)throw new InvalidDataException("Entry manifest inspection output reservation exceeded.");reserved+=n;}
        void Issue(string value){Charge(1L+value.Length);if(issues>=l.MaxIssues)throw new InvalidDataException("Entry manifest inspection issue budget exceeded.");Reserve(128L+6L*value.Length);issues++;}
        // Preflight private metadata before calling Parts or allocating a name snapshot/set.
        if(archive.Entries.Count>l.MaxParts)throw new InvalidDataException("Entry manifest inspection ZIP metadata count exceeded.");
        long characters=0;foreach(var entry in archive.Entries){Charge(1L+entry.FullName.Length);if(entry.FullName.Length>l.MaxNameCharacters-characters)throw new InvalidDataException("Entry manifest inspection name-character budget exceeded.");characters+=entry.FullName.Length;}
        Reserve(512);
        if(!entries.TryGetValue(OfdEntryManifest.PartName,out var manifestEntry))return new(false,null,entries.Count,null,null,Array.Empty<string>(),Array.Empty<string>(),Array.Empty<EntryManifestDuplicate>(),Array.Empty<EntryManifestDuplicate>(),new(work,reserved));
        if(manifestEntry.Length>l.MaxManifestBytes)throw new InvalidDataException("Entry manifest XML byte budget exceeded before read.");
        Charge(manifestEntry.Length);Reserve(manifestEntry.Length*6L); // admits model output before parsing/cloning fields
        using var input=new MemoryStream(ReadPart(OfdEntryManifest.PartName,l.MaxManifestBytes),false);var manifest=OfdEntryManifest.Parse(OfdXml.Load(input,l.MaxManifestBytes,8));
        string Location(string raw)
        {
            Charge(1L+raw.Length);var relative=raw.StartsWith('/')?raw[1..]:raw;
            if(relative.Length==0||relative.EndsWith('/'))throw new NotSupportedException("Entry manifest location must name a canonical package file.");
            // ValidateEntryName compares normalized spelling to input, so ./, ../, //,
            // URI syntax and archive-root escape are rejected instead of reinterpreted.
            return PackagePath.ValidateEntryName(relative);
        }
        var signature=Location(manifest.SignedValueLocation);
        Reserve(64L+6L*signature.Length); // report repeats this canonical location outside the retained manifest
        if(signature==OfdEntryManifest.PartName)throw new NotSupportedException("SignedValueLoc cannot alias the manifest itself.");
        var expected=new HashSet<string>(StringComparer.Ordinal){signature};var seenIds=new Dictionary<string,int>(StringComparer.Ordinal);var seenLocations=new Dictionary<string,int>(StringComparer.Ordinal);
        var missing=new List<string>();var unexpected=new List<string>();var duplicateIds=new List<EntryManifestDuplicate>();var duplicateLocations=new List<EntryManifestDuplicate>();
        for(var i=0;i<manifest.Files.Count;i++)
        {
            var file=manifest.Files[i];Charge(1L+file.Id.Length);var location=Location(file.FileLocation);
            if(!seenIds.TryAdd(file.Id,i+1)){Issue(file.Id);duplicateIds.Add(new(file.Id,seenIds[file.Id],i+1));}
            var firstLocation=seenLocations.TryAdd(location,i+1);if(!firstLocation){Issue(location);duplicateLocations.Add(new(location,seenLocations[location],i+1));}
            expected.Add(location);if(firstLocation&&!entries.ContainsKey(location)){Issue(location);missing.Add(location);}
        }
        foreach(var entry in archive.Entries)
        {
            Charge(1);if(entry.FullName.EndsWith('/')||entry.FullName==OfdEntryManifest.PartName||expected.Contains(entry.FullName))continue;
            Issue(entry.FullName);unexpected.Add(entry.FullName);
        }
        return new(true,manifest,entries.Count,signature,entries.ContainsKey(signature),missing.AsReadOnly(),unexpected.AsReadOnly(),duplicateIds.AsReadOnly(),duplicateLocations.AsReadOnly(),new(work,reserved));
    }
}
