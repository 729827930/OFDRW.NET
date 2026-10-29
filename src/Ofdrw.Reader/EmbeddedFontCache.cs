using System.Runtime.ExceptionServices;
using Ofdrw.Font;

namespace Ofdrw.Reader;

/// <summary>Reader-owned font input, expanded-face and lookup budgets. No system discovery or fallback.</summary>
public sealed record EmbeddedFontLimits(int MaxSources=32,int MaxFaces=64,long MaxInputBytes=64*1024*1024,
    long MaxDecodedBytes=64*1024*1024,long MaxWork=512*1024*1024);
public sealed record EmbeddedFontUsage(int Sources,int Faces,long InputBytes,long DecodedBytes,long Work,int FailedSources);
/// <summary>Physical package path plus selected face identity, scoped to its owning reader.
/// FaceIndex is null for an ordinary standalone font. Font is the immutable cached parsed face.</summary>
public sealed record ResolvedEmbeddedFont(string Path,int? FaceIndex,SfntFont Font);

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
    internal EmbeddedFontUsage Usage=>new(attempts,faceCount,input,decoded,work,failures.Count);
    internal EmbeddedFontCache(EmbeddedFontLimits limits,Action ensureOpen,Func<string,long> length,Func<string,long,byte[]> read)
    {
        if(limits.MaxSources is<1 or>128||limits.MaxFaces is<1 or>256||limits.MaxInputBytes is<1 or>256*1024*1024||limits.MaxDecodedBytes is<1 or>256*1024*1024||limits.MaxWork is<1 or>2147483648)throw new ArgumentOutOfRangeException(nameof(limits));
        this.limits=limits;this.ensureOpen=ensureOpen;this.length=length;this.read=read;
    }
    private void Charge(long amount)
    {if(amount<0||amount>limits.MaxWork-work)throw new InvalidDataException("Reader embedded font work budget exceeded.");work+=amount;}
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
                        var ps=font.GetUnicodeName(6);var family=font.GetUnicodeName(1);Name(ps);Name(family);Charge((ps?.Length??0)+(family?.Length??0));
                        faces[i]=new(ps,family,new(path,i,font));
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
                if(!string.Equals(probe,face.PostScriptName,StringComparison.OrdinalIgnoreCase)&&!string.Equals(probe,face.Family,StringComparison.OrdinalIgnoreCase))continue;
                if(selected!=null)throw new NotSupportedException("Embedded font collection name is ambiguous; explicit standalone face extraction is required.");selected=face;
            }
            if(selected!=null)return selected.Resolved;
        }
        throw new NotSupportedException("No unique exact FontName/FamilyName match in embedded TTC/OTC collection; fallback and fuzzy replacement are unsupported.");
    }
}
