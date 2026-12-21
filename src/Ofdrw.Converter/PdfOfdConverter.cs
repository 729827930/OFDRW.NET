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
}

public sealed record PdfOfdPageInfo(int PageNumber,double WidthMm,double HeightMm,int Runs,int GraphicsPaths=0,int Images=0);

/// <summary>Minimal PDF→OFD conversion for the bounded text-only subset (default), plus opt-in
/// vector path/color/graphics-state (m/l/c/re/h/S/f/cm/q/Q/rg/RG) and Flate/DCT RGB/Grayscale
/// Image XObject (Do) expansion via PdfOfdConversionOptions. Caller-provided licensed TrueType/OTF
/// font required; Type3/encryption/shadings/masks refuse. Not a general PDF converter.</summary>
public sealed record PdfOfdConversionResult(int PageCount,OfdPackageBuilder Package,IReadOnlyList<PdfOfdPageInfo> Pages);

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
        var font=SfntFont.Load(fontBytes);var docId=System.Convert.ToHexString(SHA256.HashData(pdf))[..32];var builder=new FixedDocumentBuilder(new(docId,Title:"PDF conversion",Creator:"OFDRW.NET PDF conversion"),new(0,0,100,100));
        if(options.AutoSubsetFont)builder.AutoSubsetEmbeddedFonts=true;
        OfdId? fontId=options.OmitUnusedFont?null:builder.AddEmbeddedFont("caller",fontBytes);
        var registeredImages=new Dictionary<string,OfdId>(StringComparer.Ordinal);
        var pages=new List<PdfOfdPageInfo>();var totalRuns=0;var totalChars=0;
        var allowOps=options.IncludeGraphics||options.IncludeImages;
        for(var index=0;index<info.PageCount;index++)
        {
            var pageInfo=info.Pages[index];var widthMm=pageInfo.Width*PointsToMm;var heightMm=pageInfo.Height*PointsToMm;
            if(widthMm<=0||heightMm<=0)throw new InvalidDataException("PDF page MediaBox is invalid.");
            var gfx=PdfGraphicsExtractor.Extract(reader,pageDicts[index],pageInfo.Width,pageInfo.Height,new(),options.IncludeGraphics,options.IncludeImages,options.AllowClipOperators);
            var runs=PdfTextExtractor.Layout(reader,pageDicts[index],new(),allowGraphicsOperators:allowOps,allowClipOperators:options.AllowClipOperators);if(runs.Count>limits.MaxRunsPerPage)throw new InvalidDataException("PDF conversion text-run limit exceeded.");
            var page=builder.AddPage(new Box(0,0,widthMm,heightMm));
            foreach(var img in gfx.Images)
            {
                var key=$"{index}:{img.ResourceName}";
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
            foreach(var path in gfx.Paths)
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
            foreach(var run in runs)
            {
                chars=checked(chars+run.Text.Length);if(chars>limits.MaxCharacters)throw new InvalidDataException("PDF conversion character limit exceeded.");
                foreach(var rune in run.Text.EnumerateRunes())
                {
                    if(Rune.IsWhiteSpace(rune))continue;
                    if(font.GetGlyphId(rune.Value)==0)throw new NotSupportedException("Caller-provided font has no glyph for PDF text: "+rune.ToString());
                }
                var sizeMm=run.Size*PointsToMm;if(sizeMm<=0||sizeMm>1000)throw new InvalidDataException("PDF text size is out of bounds.");
                var xMm=run.X*PointsToMm;var yMm=(pageInfo.Height-run.Y)*PointsToMm;
                if(xMm<0||yMm<0||xMm>widthMm||yMm>heightMm)throw new InvalidDataException("PDF text position is outside the page.");
                var measuredAdvance=font.Measure(run.Text,sizeMm).Advance;
                var width=Math.Max(sizeMm*0.5,measuredAdvance+sizeMm*0.35);
                var boxY=Math.Max(0,yMm-sizeMm);
                var localY=yMm-boxY;
                var boxH=Math.Min(Math.Max(0.1,heightMm-boxY),Math.Max(localY+sizeMm*0.4,sizeMm*1.4));
                var boundary=new Box(xMm,boxY,Math.Min(width,Math.Max(0.1,widthMm-xMm)),boxH);
                fontId??=builder.AddEmbeddedFont("caller",fontBytes);
                page.AddText(run.Text,boundary,fontId.Value,sizeMm,y:localY);
            }
            totalRuns+=runs.Count;totalChars+=chars;
            pages.Add(new(index+1,widthMm,heightMm,runs.Count,gfx.Paths.Count,gfx.Images.Count));
        }
        using var probe=new MemoryStream();builder.Write(probe);probe.Position=0;using var check=OfdReader.Open(probe);
        if(check.GetPageCount()!=info.PageCount)throw new InvalidDataException("Converted OFD page count differs from PDF.");
        for(var page=1;page<=info.PageCount;page++)
        {
            var expected=string.Concat(PdfTextExtractor.Layout(reader,pageDicts[page-1],new(),allowGraphicsOperators:allowOps,allowClipOperators:options.AllowClipOperators).Select(r=>r.Text));
            var actual=string.Concat(check.GetPageText(page));
            if(!string.Equals(expected,actual,StringComparison.Ordinal))throw new InvalidDataException("Converted OFD text differs from PDF page text.");
        }
        return new(info.PageCount,builder.BuildPackage(),Array.AsReadOnly(pages.ToArray()));
    }
}
