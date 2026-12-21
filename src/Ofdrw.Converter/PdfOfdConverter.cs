using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

namespace Ofdrw.Converter;

public sealed record PdfOfdLimits(int MaxPages=256,int MaxRunsPerPage=10000,int MaxCharacters=200000);

public sealed record PdfOfdConversionOptions(bool IncludeGraphics=false,bool IncludeImages=false,PdfOfdLimits? Limits=null)
{
    public bool AllowClipOperators { get; init; }
    public bool OmitUnusedFont { get; init; }
    public bool AutoSubsetFont { get; init; }
    public PdfInputLimits? InputLimits { get; init; }
    public Func<PdfFontReference,PdfResolvedFont?>? FontResolver { get; init; }
    public bool PreferEmbeddedPdfFonts { get; init; } = true;
    public bool SynthesizeBoldStroke { get; init; } = false;
    public double SyntheticBoldStrokeRatio { get; init; } = 0.012;
    public bool AllowTransformedTextMatrix { get; init; } = false;
    public bool FlattenAcroFormFields { get; init; } = false;
    public bool AllowType3Fonts { get; init; } = false;
    public bool AllowSoftMaskAndBlendDegradation { get; init; } = false;

    /// <summary>Creates a lenient conversion preset enabling xref/stream recovery, AcroForm flattening, Type3 outline conversion, rotated text matrices, and SMask/BlendMode degradation with diagnostics.</summary>
    public static PdfOfdConversionOptions CreateLenient(Func<PdfFontReference, PdfResolvedFont?>? fontResolver = null, string? password = null) => new(
        IncludeGraphics: true,
        IncludeImages: true)
    {
        AllowClipOperators = true,
        AllowTransformedTextMatrix = true,
        FlattenAcroFormFields = true,
        AllowType3Fonts = true,
        AllowSoftMaskAndBlendDegradation = true,
        OmitUnusedFont = true,
        AutoSubsetFont = true,
        FontResolver = fontResolver,
        InputLimits = new PdfInputLimits
        {
            AllowXRefStreams = true,
            AllowCropBoxAndRotate = true,
            AllowStandardEncryption = true,
            AllowOffsetStartXRef = true,
            LenientRecovery = true,
            Password = password
        }
    };
}

public sealed record PdfOfdPageInfo(int PageNumber,double WidthMm,double HeightMm,int Runs,int GraphicsPaths=0,int Images=0);

/// <summary>Bounded PDF→OFD conversion result with optional recovery/degradation diagnostics.</summary>
public sealed record PdfOfdConversionResult(int PageCount,OfdPackageBuilder Package,IReadOnlyList<PdfOfdPageInfo> Pages)
{
    public IReadOnlyList<string> Diagnostics { get; init; } = [];
}

public static class PdfOfdConverter
{
    private const double PointsToMm=25.4/72d;

    public static PdfOfdConversionResult Convert(ReadOnlySpan<byte> pdf,ReadOnlySpan<byte> fontBytes,PdfOfdLimits? limits=null) =>
        Convert(pdf,fontBytes,new PdfOfdConversionOptions(IncludeGraphics:false,IncludeImages:false,Limits:limits));

    public static PdfOfdConversionResult Convert(ReadOnlySpan<byte> pdf,ReadOnlySpan<byte> fontBytes,PdfOfdConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var limits=options.Limits??new();if(limits.MaxPages<1||limits.MaxRunsPerPage<1||limits.MaxCharacters<1)throw new ArgumentOutOfRangeException(nameof(options));
        var inputLimits=options.InputLimits??new PdfInputLimits();
        var info=PdfInput.Inspect(pdf,inputLimits);var reader=PdfInput.OpenReader(pdf,inputLimits,out var pageDicts);
        if(info.PageCount!=pageDicts.Count)throw new InvalidDataException("PDF page dictionary count differs from inspected pages.");
        if(info.PageCount>limits.MaxPages)throw new InvalidDataException("PDF conversion page limit exceeded.");
        var fallbackBytes=NormalizeFontBytes(fontBytes);
        var fallbackFont=SfntFont.Load(fallbackBytes);
        var docId=System.Convert.ToHexString(SHA256.HashData(pdf))[..32];var builder=new FixedDocumentBuilder(new(docId,Title:"PDF conversion",Creator:"OFDRW.NET PDF conversion"),new(0,0,100,100));
        if(options.AutoSubsetFont)builder.AutoSubsetEmbeddedFonts=true;
        var fallbackEntry=new FontEntry(options.OmitUnusedFont?null:builder.AddEmbeddedFont("caller",fallbackBytes),fallbackBytes,fallbackFont,"caller",null,false,false);
        var resolvedCache=new Dictionary<string,FontEntry?>(StringComparer.Ordinal);
        var embeddedByHash=new Dictionary<string,FontEntry>(StringComparer.Ordinal);
        var fallbackHash=ComputeHash(fallbackBytes);
        embeddedByHash[fallbackHash]=fallbackEntry;
        var registeredImages=new Dictionary<string,OfdId>(StringComparer.Ordinal);
        var diagnostics=new List<string>(reader.RecoveryDiagnostics);
        var expectedPageTexts=new string[info.PageCount];
        var pages=new List<PdfOfdPageInfo>();var totalRuns=0;var totalChars=0;
        var allowOps=options.IncludeGraphics||options.IncludeImages;
        FontEntry EnsureRegistered(FontEntry entry)
        {
            var hash=ComputeHash(entry.Bytes);
            if(embeddedByHash.TryGetValue(hash,out var latest)&&latest.Id is not null)return latest;
            if(entry.Id is not null)return entry;
            var id=builder.AddEmbeddedFont(entry.FontName,entry.Bytes,entry.FamilyName);
            var registered=entry with{Id=id};
            embeddedByHash[hash]=registered;
            return registered;
        }
        bool CoversRunes(SfntFont metrics,string text)
        {
            foreach(var rune in text.EnumerateRunes())
            {
                if(Rune.IsWhiteSpace(rune))continue;
                if(metrics.GetGlyphId(rune.Value)==0)return false;
            }
            return true;
        }
        FontEntry? TryPrepareFont(byte[] bytes,string fontName,string? familyName,bool isDedicatedBold,bool isDedicatedItalic)
        {
            try
            {
                var normalized=NormalizeFontBytes(bytes);
                var hash=ComputeHash(normalized);
                if(embeddedByHash.TryGetValue(hash,out var existing))
                {
                    var updated=existing with
                    {
                        FontName=existing.Id is null&&existing.FontName=="caller"&&fontName!="caller"?fontName:existing.FontName,
                        FamilyName=existing.Id is null&&existing.FamilyName is null&&familyName is not null?familyName:existing.FamilyName,
                        IsDedicatedBold=existing.IsDedicatedBold||isDedicatedBold,
                        IsDedicatedItalic=existing.IsDedicatedItalic||isDedicatedItalic
                    };
                    embeddedByHash[hash]=updated;
                    return updated;
                }
                var metrics=SfntFont.Load(normalized);
                if(!metrics.CanEmbedOutlines)return null;
                var entry=new FontEntry(null,normalized,metrics,fontName,familyName,isDedicatedBold,isDedicatedItalic);
                embeddedByHash[hash]=entry;
                return entry;
            }
            catch(Exception ex) when(ex is InvalidDataException or NotSupportedException)
            {
                return null;
            }
        }
        for(var index=0;index<info.PageCount;index++)
        {
            var pageInfo=info.Pages[index];var widthMm=pageInfo.Width*PointsToMm;var heightMm=pageInfo.Height*PointsToMm;
            if(widthMm<=0||heightMm<=0)throw new InvalidDataException("PDF page MediaBox is invalid.");
            var gfx=PdfGraphicsExtractor.Extract(reader,pageDicts[index],pageInfo.Width,pageInfo.Height,new(),options.IncludeGraphics,options.IncludeImages,options.AllowClipOperators,options.AllowSoftMaskAndBlendDegradation,diagnostics);
            var textLimits=new PdfTextLimits{AllowTransformedTextMatrix=options.AllowTransformedTextMatrix,AllowType3Fonts=options.AllowType3Fonts};
            var pagePaths=new List<ExtractedPdfPath>(gfx.Paths);
            var pageImages=new List<ExtractedPdfImage>(gfx.Images);
            var allRuns=new List<PdfTextExtractor.PdfTextRun>(PdfTextExtractor.Layout(reader,pageDicts[index],textLimits,allowGraphicsOperators:allowOps,allowClipOperators:options.AllowClipOperators,type3Paths:pagePaths,type3Images:pageImages,pageWidthPt:pageInfo.Width,pageHeightPt:pageInfo.Height,diagnostics:diagnostics));
            if(options.FlattenAcroFormFields)
                PdfAcroFormFlattener.FlattenPageWidgets(reader,pageDicts[index],pageInfo.Width,pageInfo.Height,textLimits,options.AllowClipOperators,options.AllowSoftMaskAndBlendDegradation,pagePaths,pageImages,allRuns,diagnostics);
            if(allRuns.Count>limits.MaxRunsPerPage)throw new InvalidDataException("PDF conversion text-run limit exceeded.");
            expectedPageTexts[index]=string.Concat(allRuns.Select(r=>r.Text));
            var page=builder.AddPage(new Box(0,0,widthMm,heightMm));
            foreach(var img in pageImages)
            {
                var key=img.JpegBytes is not null
                    ? $"JPEG:{ComputeHash(img.JpegBytes)}"
                    : img.RgbaPixels is not null
                        ? $"RGBA:{img.Width}x{img.Height}:{ComputeHash(img.RgbaPixels)}"
                        : $"RGB:{img.Width}x{img.Height}:{ComputeHash(img.RgbPixels!)}";
                if(!registeredImages.TryGetValue(key,out var imgId))
                {
                    imgId=img.JpegBytes is not null
                        ? builder.AddEncodedImage(img.JpegBytes,"JPEG")
                        : img.RgbaPixels is not null
                            ? builder.AddRgbaImage(img.Width,img.Height,img.RgbaPixels)
                            : builder.AddRgbImage(img.Width,img.Height,img.RgbPixels!);
                    registeredImages[key]=imgId;
                }
                page.AddImage(imgId,img.Boundary,
                    (img.Alpha<255||img.Clips is not null)
                        ? new GraphicStyle(Alpha:img.Alpha<255?img.Alpha:null,Clips:img.Clips)
                        : null);
            }
            foreach(var path in pagePaths)
            {
                var style=new GraphicStyle(LineWidth:path.LineWidthMm,Clips:path.Clips)
                {
                    Cap=path.Cap,
                    Join=path.Join,
                    DashPattern=path.DashPattern,
                    DashOffset=path.DashOffset,
                    MiterLimit=path.MiterLimit
                };
                page.AddPath(path.Path,path.Boundary,path.Stroke,path.Fill,
                    path.Stroke?path.StrokeColor:null,
                    path.Fill?path.FillColor:null,
                    style,
                    evenOdd:path.EvenOdd);
            }
            var chars=0;
            foreach(var run in allRuns)
            {
                chars=checked(chars+run.Text.Length);if(chars>limits.MaxCharacters)throw new InvalidDataException("PDF conversion character limit exceeded.");
                FontEntry? chosen=null;
                if(options.PreferEmbeddedPdfFonts&&run.EmbeddedFontBytes is not null)
                {
                    var embKey="emb:"+ComputeHash(run.EmbeddedFontBytes);
                    if(!resolvedCache.TryGetValue(embKey,out var embEntry))
                    {
                        var embName=!string.IsNullOrWhiteSpace(run.Font?.FamilyName)?run.Font!.FamilyName:!string.IsNullOrWhiteSpace(run.Font?.RawName)?run.Font!.RawName:"embedded";
                        embEntry=TryPrepareFont(run.EmbeddedFontBytes,embName,run.Font?.FamilyName,run.Font?.IsBold==true,run.Font?.IsItalic==true);
                        resolvedCache[embKey]=embEntry;
                    }
                    if(embEntry is not null&&CoversRunes(embEntry.Metrics,run.Text))chosen=embEntry;
                }
                if(chosen is null&&options.FontResolver is not null&&run.Font is not null)
                {
                    var resKey=$"res:{run.Font.RawName}|{run.Font.IsBold}|{run.Font.IsItalic}|{run.Font.HasEmbeddedFont}";
                    if(!resolvedCache.TryGetValue(resKey,out var resEntry))
                    {
                        var resolved=options.FontResolver(run.Font);
                        if(resolved is not null)
                        {
                            var name=!string.IsNullOrWhiteSpace(resolved.FontName)?resolved.FontName:!string.IsNullOrWhiteSpace(run.Font.FamilyName)?run.Font.FamilyName:"resolved";
                            resEntry=TryPrepareFont(resolved.FontBytes,name,resolved.FamilyName??run.Font.FamilyName,resolved.IsDedicatedBoldFace,resolved.IsDedicatedItalicFace);
                        }
                        resolvedCache[resKey]=resEntry;
                    }
                    if(resEntry is not null&&CoversRunes(resEntry.Metrics,run.Text))chosen=resEntry;
                }
                if(chosen is null)
                {
                    foreach(var rune in run.Text.EnumerateRunes())
                    {
                        if(Rune.IsWhiteSpace(rune))continue;
                        if(fallbackFont.GetGlyphId(rune.Value)==0)throw new NotSupportedException("Caller-provided font has no glyph for PDF text: "+rune.ToString());
                    }
                    chosen=EnsureRegistered(embeddedByHash[fallbackHash]);
                    fallbackEntry=chosen;
                }
                else
                {
                    chosen=EnsureRegistered(chosen);
                }
                var sizeMm=run.Size*PointsToMm;if(sizeMm<=0||sizeMm>1000)throw new InvalidDataException("PDF text size is out of bounds.");
                var xMm=run.X*PointsToMm;var yMm=(pageInfo.Height-run.Y)*PointsToMm;
                if(xMm<0||yMm<0||xMm>widthMm||yMm>heightMm)throw new InvalidDataException("PDF text position is outside the page.");
                var isBold=run.Font?.IsBold==true;
                var isItalic=run.Font?.IsItalic==true;
                int? weight=isBold?Math.Clamp(run.Font?.FontWeight??700,600,900):null;
                var applyStroke=run.IsStroked||(isBold&&!chosen.IsDedicatedBold&&options.SynthesizeBoldStroke&&options.SyntheticBoldStrokeRatio>0);
                var strokeWidthMm=applyStroke?Math.Max(0.03,Math.Round(sizeMm*options.SyntheticBoldStrokeRatio,3)):0;
                var measuredAdvance=chosen.Metrics.Measure(run.Text,sizeMm).Advance;
                var width=Math.Max(sizeMm*0.5,measuredAdvance+sizeMm*0.35+(applyStroke?strokeWidthMm*2:0));
                var boxY=Math.Max(0,yMm-sizeMm);
                var localY=yMm-boxY;
                var boxH=Math.Min(Math.Max(0.1,heightMm-boxY),Math.Max(localY+sizeMm*0.4,sizeMm*1.4));
                var hasTransform=Math.Abs(run.M12)>1e-6||Math.Abs(run.M21)>1e-6||Math.Abs(run.M11-1)>1e-6||Math.Abs(run.M22-1)>1e-6;
                var transform=hasTransform?new AffineMatrix(run.M11,run.M12,run.M21,run.M22,0,0):(AffineMatrix?)null;
                var boundary=hasTransform
                    ? new Box(xMm,boxY,Math.Min(Math.Max(width,sizeMm*1.4),Math.Max(0.1,widthMm-xMm)),Math.Min(Math.Max(boxH,width),Math.Max(0.1,heightMm-boxY)))
                    : new Box(xMm,boxY,Math.Min(width,Math.Max(0.1,widthMm-xMm)),boxH);
                var textStyle=(applyStroke||transform.HasValue)
                    ? new GraphicStyle(
                        LineWidth:applyStroke?strokeWidthMm:null,
                        FillColor:applyStroke?new OfdColor([0,0,0]):null,
                        StrokeColor:applyStroke?new OfdColor([0,0,0]):null,
                        Transform:transform)
                    : null;
                page.AddStyledText(run.Text,boundary,chosen.Id!.Value,sizeMm,stroke:run.IsInvisible?false:applyStroke,fill:!run.IsInvisible,weight:weight,italic:isItalic,y:localY,style:textStyle);
            }
            totalRuns+=allRuns.Count;totalChars+=chars;
            pages.Add(new(index+1,widthMm,heightMm,allRuns.Count,pagePaths.Count,pageImages.Count));
        }
        using var probe=new MemoryStream();builder.Write(probe);probe.Position=0;using var check=OfdReader.Open(probe);
        if(check.GetPageCount()!=info.PageCount)throw new InvalidDataException("Converted OFD page count differs from PDF.");
        for(var page=1;page<=info.PageCount;page++)
        {
            var expected=expectedPageTexts[page-1];
            var actual=string.Concat(check.GetPageText(page));
            if(!string.Equals(expected,actual,StringComparison.Ordinal))throw new InvalidDataException("Converted OFD text differs from PDF page text.");
        }
        return new(info.PageCount,builder.BuildPackage(),Array.AsReadOnly(pages.ToArray()))
        {
            Diagnostics=Array.AsReadOnly(diagnostics.ToArray())
        };
    }

    private sealed record FontEntry(OfdId? Id,byte[] Bytes,SfntFont Metrics,string FontName,string? FamilyName,bool IsDedicatedBold,bool IsDedicatedItalic);

    private static string ComputeHash(byte[] data)=>System.Convert.ToHexString(SHA256.HashData(data));

    private static byte[] NormalizeFontBytes(ReadOnlySpan<byte> data)
    {
        if(data.Length>=4&&BinaryPrimitives.ReadUInt32BigEndian(data)==0x74746366u)
            return SfntFontCollection.Load(data).ExtractFace(0,stripBitmapTables:true);
        return SfntFontCollection.StripOptionalBitmapTables(data);
    }
}
