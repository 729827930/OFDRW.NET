using System.Buffers.Binary;
using Ofdrw.Font;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

public sealed record OfdFontSubsetLimits(int MaxFonts=64,long MaxOutputBytes=64*1024*1024,TtfSubsetLimits? Ttf=null,TtfSubsetOptions? TtfOptions=null,bool SkipUnsupportedFonts=false);

/// <summary>One font data part attempted by <see cref="OfdFontSubsetter"/>. Replaced=false means the
/// TrueType subset was not smaller (or the font had no listed used glyphs), so original bytes were kept.</summary>
public sealed record OfdFontSubsetPart(string PartPath,int OriginalBytes,int NewBytes,int UsedGlyphs,bool Replaced)
{
    public string? SkipReason {get;init;}
}

/// <summary>Atomic new package plus reported font-part changes. The source reader and files are not modified.</summary>
public sealed record OfdFontSubsetResult(int DocumentIndex,int ReplacedFonts,int SkippedFonts,long OriginalFontBytes,long SubsetFontBytes,
    IReadOnlyList<OfdFontSubsetPart> Parts,OfdPackageBuilder Package);

/// <summary>First bounded OFD font-subset application: replaces only referenced TrueType FontFile payloads
/// with glyph-ID-preserving subsets from <see cref="TtfSubsetter"/>, leaving every other package part byte-exact.
/// CFF/collection/retained-composite fonts refuse; no cmap/hmtx pruning, glyph renumbering or PDF/A claims.
/// Output is validated by reopening and comparing document/page counts before it is returned.</summary>
public static class OfdFontSubsetter
{
    public static OfdFontSubsetResult Build(OfdReader reader,int documentIndex=0,OfdFontSubsetLimits? limits=null)
    {
        ArgumentNullException.ThrowIfNull(reader);limits??=new();
        if(limits.MaxFonts is <1 or >1024||limits.MaxOutputBytes is <1 or >512L*1024*1024)throw new ArgumentOutOfRangeException(nameof(limits));
        var report=reader.ReadFontSubsetReport(documentIndex);
        if(report.Fonts.Count>limits.MaxFonts)throw new InvalidDataException("OFD font subset font limit exceeded.");
        var replacements=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        var changed=new List<OfdFontSubsetPart>();long original=0,subsetBytes=0;var replaced=0;var skipped=0;
        foreach(var usage in report.Fonts)
        {
            var ids=usage.UsedGlyphIds;
            if(ids.Count==0){skipped++;changed.Add(new(usage.FontDataPath,0,0,0,false));continue;}
            try
            {
            if(usage.IsCff&&(limits.TtfOptions?.RenumberGlyphs==true||limits.TtfOptions?.PruneCmap==true))throw new NotSupportedException("CFF fonts support only same-length charstring culling, not glyph renumbering or cmap pruning: "+usage.FontDataPath);
            var originalData=reader.ReadPart(usage.FontDataPath);var subsetSource=originalData;
            if(originalData.Length>=4&&BinaryPrimitives.ReadUInt32BigEndian(originalData)==0x74746366)
            {
                if(usage.FaceIndex is not int faceIndex)throw new NotSupportedException("Collection font usage has no resolved face index: "+usage.FontDataPath);
                var collection=SfntFontCollection.Load(originalData);if(faceIndex<0||faceIndex>=collection.Count)throw new InvalidDataException("Resolved collection face index is outside the collection.");
                subsetSource=collection.ExtractFace(faceIndex);
            }
            if(usage.IsCff)
            {
                CffSubsetResult cffResult;try{cffResult=CffShortener.Shorten(subsetSource,ids);}catch(NotSupportedException){cffResult=CffSubsetter.Cull(subsetSource,ids);}
                original+=originalData.Length;
                if(!cffResult.Changed){skipped++;subsetBytes+=originalData.Length;changed.Add(new(usage.FontDataPath,originalData.Length,originalData.Length,ids.Count,false){SkipReason="CFF font had no unused glyph outlines to cull."});continue;}
                replacements.Add(usage.FontDataPath,cffResult.FontBytes);replaced++;subsetBytes+=cffResult.NewBytes;
                changed.Add(new(usage.FontDataPath,originalData.Length,cffResult.NewBytes,ids.Count,true));continue;
            }
            var result=TtfSubsetter.Subset(subsetSource,ids,limits.Ttf,limits.TtfOptions);
            original+=originalData.Length;
            if(result.NewBytes>=subsetSource.Length){skipped++;subsetBytes+=originalData.Length;changed.Add(new(usage.FontDataPath,originalData.Length,originalData.Length,ids.Count,false));continue;}
            replacements.Add(usage.FontDataPath,result.FontBytes);replaced++;subsetBytes+=result.NewBytes;
            changed.Add(new(usage.FontDataPath,originalData.Length,result.NewBytes,ids.Count,true));
            }
            catch(Exception error)when(limits.SkipUnsupportedFonts&&error is NotSupportedException or InvalidDataException)
            {
                skipped++;changed.Add(new(usage.FontDataPath,0,0,0,false){SkipReason=error.Message});
            }
        }
        var builder=new OfdPackageBuilder();long outputBytes=0;
        foreach(var part in reader.Parts)
        {
            var bytes=replacements.TryGetValue(part,out var updated)?updated:reader.ReadPart(part);
            outputBytes=checked(outputBytes+bytes.Length);
            if(outputBytes>limits.MaxOutputBytes)throw new InvalidDataException("OFD font subset package output byte limit exceeded.");
            builder.AddPart(part,bytes);
        }
        using(var probe=new MemoryStream())
        {
            builder.Write(probe);probe.Position=0;
            using var check=OfdReader.Open(probe);
            if(check.Root.Documents.Count!=reader.Root.Documents.Count)throw new InvalidDataException("OFD font subset package changed the document count.");
            for(var i=0;i<check.Root.Documents.Count;i++)if(check.GetPageCount(i)!=reader.GetPageCount(i))throw new InvalidDataException("OFD font subset package changed a page count.");
        }
        return new(documentIndex,replaced,skipped,original,subsetBytes,Array.AsReadOnly(changed.ToArray()),builder);
    }
}
