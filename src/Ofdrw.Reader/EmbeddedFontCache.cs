using System.Runtime.ExceptionServices;
using Ofdrw.Font;

namespace Ofdrw.Reader;

/// <summary>Reader-owned font input, expanded-face and lookup budgets. No system discovery or fallback.</summary>
public sealed record EmbeddedFontLimits(int MaxSources=32,int MaxFaces=64,long MaxInputBytes=64*1024*1024,
    long MaxDecodedBytes=64*1024*1024,long MaxWork=512*1024*1024)
{
    public int MaxNameRecords {get;init;}=8192;
    public long MaxNameCharacters {get;init;}=256*1024;
    public long MaxNameWork {get;init;}=64*1024*1024;
}
public sealed record EmbeddedFontUsage(int Sources,int Faces,long InputBytes,long DecodedBytes,long Work,int FailedSources);
public sealed record EmbeddedFontNameUsage(int Records,long Characters,long Work);
/// <summary>Physical package path plus selected face identity, scoped to its owning reader.
/// FaceIndex is null for an ordinary standalone font. Font is the immutable cached parsed face.</summary>
public sealed record ResolvedEmbeddedFont(string Path,int? FaceIndex,SfntFont Font)
{public IReadOnlyList<FontNameRecord> NameAliases {get;init;}=Array.Empty<FontNameRecord>();}

internal sealed class EmbeddedFontCache
{
    private sealed record Face(string? PostScriptName,string? Family,ResolvedEmbeddedFont Resolved);
    private readonly Dictionary<string,Face[]> sources=new(StringComparer.Ordinal);
    private readonly Dictionary<string,ExceptionDispatchInfo> failures=new(StringComparer.Ordinal);
    private readonly EmbeddedFontLimits limits;
    private readonly Action ensureOpen;
    private readonly Func<string,long> length;
    private readonly Func<string,long,byte[]> read;
    private long input,decoded,work;
    private int attempts,faceCount;
    private int nameRecords;
    private long nameCharacters,nameWork;
    internal EmbeddedFontUsage Usage=>new(attempts,faceCount,input,decoded,work,failures.Count);
    internal EmbeddedFontNameUsage NameUsage=>new(nameRecords,nameCharacters,nameWork);
    internal EmbeddedFontCache(EmbeddedFontLimits limits,Action ensureOpen,Func<string,long> length,Func<string,long,byte[]> read)
    {
        if(limits.MaxSources is<1 or>128||limits.MaxFaces is<1 or>256||limits.MaxInputBytes is<1 or>256*1024*1024||limits.MaxDecodedBytes is<1 or>256*1024*1024||limits.MaxWork is<1 or>2147483648)throw new ArgumentOutOfRangeException(nameof(limits));
        if(limits.MaxNameRecords is<1 or>65536||limits.MaxNameCharacters is<1 or>4*1024*1024||limits.MaxNameWork is<1 or>536870912)throw new ArgumentOutOfRangeException(nameof(limits));
        this.limits=limits;this.ensureOpen=ensureOpen;this.length=length;this.read=read;
    }
    private void Charge(long amount)
    {if(amount<0||amount>limits.MaxWork-work)throw new InvalidDataException("Reader embedded font work budget exceeded.");work+=amount;}
    private void ChargeNames(int records,int characters,long cost)
    {
        if(records<0||characters<0||cost<0||records>limits.MaxNameRecords-nameRecords||characters>limits.MaxNameCharacters-nameCharacters||cost>limits.MaxNameWork-nameWork)throw new InvalidDataException("Reader aggregate localized font name budget exceeded.");
        nameRecords+=records;nameCharacters+=characters;nameWork+=cost;
    }
    private void ReserveFace(int bytes)
    {
        if(faceCount>=limits.MaxFaces||bytes>limits.MaxDecodedBytes-decoded)throw new InvalidDataException("Reader embedded font expanded face/count budget exceeded.");
        Charge(2L*bytes);faceCount++;decoded+=bytes;
    }
    private static void Name(string? value)
    {
        if(value==null)return;
        if(value.Length>4096||value.Any(char.IsControl))throw new NotSupportedException("Font selection names require at most4096 non-control Unicode characters.");
        try{_ = new System.Text.UnicodeEncoding(false,false,true).GetByteCount(value);}
        catch(System.Text.EncoderFallbackException e){throw new InvalidDataException("Malformed Unicode font selection name.",e);}
    }
    internal ResolvedEmbeddedFont Load(string path,string fontName,string? familyName)
    {
        ensureOpen();Charge((long)path.Length+fontName.Length+(familyName?.Length??0)+1);Name(fontName);Name(familyName);
        if(failures.TryGetValue(path,out var failure))failure.Throw();
        if(!sources.TryGetValue(path,out var faces))
        {
            if(attempts>=limits.MaxSources)throw new InvalidDataException("Reader embedded font source budget exceeded.");attempts++;
            try
            {
                if(faceCount>=limits.MaxFaces||decoded>=limits.MaxDecodedBytes)throw new InvalidDataException("Reader embedded font expanded face/count budget exceeded.");
                var size=length(path);
                if(size<0||size>32*1024*1024||size>limits.MaxInputBytes-input)throw new InvalidDataException("Reader embedded font input byte budget exceeded.");
                Charge(3*size);input+=size;var bytes=read(path,size);
                if(bytes.LongLength!=size)throw new InvalidDataException("Embedded font size changed during load.");
                if(bytes.AsSpan().StartsWith("ttcf"u8))
                {
                    // Every candidate must be decodable before uniqueness can be established.
                    // Do not silently skip unsupported/malformed faces and choose another face.
                    var collection=SfntFontCollection.Load(bytes,new(MaxFaces:limits.MaxFaces,MaxExpandedBytes:2*(limits.MaxDecodedBytes-decoded),MaxWork:Math.Max(1,limits.MaxWork-work)),Charge);
                    var expanded=Enumerable.Range(0,collection.Count).Sum(i=>(long)collection.GetFaceLength(i));
                    if(collection.Count>limits.MaxFaces-faceCount||expanded>limits.MaxDecodedBytes-decoded)throw new InvalidDataException("Reader embedded font aggregate expanded face/count budget exceeded before decoding.");
                    faces=new Face[collection.Count];
                    for(var i=0;i<faces.Length;i++)
                    {
                        ReserveFace(collection.GetFaceLength(i));var font=collection.GetFont(i);
                        var aliases=new List<FontNameRecord>();
                        foreach(var nameId in new ushort[]{1,6})
                        {
                            var entries=font.GetUnicodeNames(nameId,aggregateCharge:ChargeNames);
                            foreach(var entry in entries)
                            {
                                Name(entry.Text);
                                if(nameId==6&&(entry.Text.Length is<1 or>63||entry.Text.Any(c=>c<'!'||c>'~'||"[](){}<>/%".Contains(c))))throw new NotSupportedException("PostScript name6 requires1..63 permitted ASCII characters; localized families belong in name1.");
                                aliases.Add(entry);
                            }
                        }
                        // Preserve the existing font-work accounting category using the old
                        // preference order over supported records. Do not call the legacy
                        // parser here: it also admits unspecified platform0 encoding IDs.
                        string? Preferred(ushort id)
                        {
                            string? text=null;var priority=-1;
                            foreach(var entry in aliases.Where(e=>e.NameId==id))
                            {ChargeNames(0,0,1);var p=entry.LanguageId==0x409?2:entry.PlatformId==0?1:0;if(p>priority){text=entry.Text;priority=p;}}
                            return text;
                        }
                        var ps=Preferred(6);var family=Preferred(1);Charge((ps?.Length??0)+(family?.Length??0));
                        faces[i]=new(ps,family,new(path,i,font){NameAliases=aliases.AsReadOnly()});
                    }
                }
                else
                {
                    ReserveFace(bytes.Length);faces=[new(null,null,new(path,null,SfntFont.Load(bytes)))];
                }
                sources.Add(path,faces);
            }
            catch(Exception e) when(e is InvalidDataException or NotSupportedException or KeyNotFoundException or ArgumentException)
            {failures.Add(path,ExceptionDispatchInfo.Capture(e));throw;}
        }
        if(faces.Length==1&&faces[0].Resolved.FaceIndex==null)return faces[0].Resolved;
        foreach(var probe in new[]{fontName,familyName})
        {
            if(string.IsNullOrEmpty(probe))continue;
            Face? selected=null;
            foreach(var face in faces)
            {
                Charge((long)probe.Length+(face.PostScriptName?.Length??0)+(face.Family?.Length??0)+1);
                var match=false;
                foreach(var alias in face.Resolved.NameAliases)
                {ChargeNames(0,0,(long)probe.Length+alias.Text.Length+1);if(string.Equals(probe,alias.Text,StringComparison.OrdinalIgnoreCase))match=true;}
                if(!match)continue;
                if(selected!=null)throw new NotSupportedException("Embedded font collection name is ambiguous; explicit standalone face extraction is required.");selected=face;
            }
            if(selected!=null)return selected.Resolved;
        }
        throw new NotSupportedException("No unique exact FontName/FamilyName match in embedded TTC/OTC collection; fallback and fuzzy replacement are unsupported.");
    }
}
