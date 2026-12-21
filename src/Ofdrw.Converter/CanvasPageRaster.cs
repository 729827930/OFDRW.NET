using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Reader;

namespace Ofdrw.Converter;

internal sealed record CanvasRasterPage(int Page,int Width,int Height,string Name);
internal sealed record CanvasRasterPlan(IReadOnlyList<CanvasRasterPage> Pages,Rgba Background,uint Density,IReadOnlyList<StampOverlayItem>? Stamps=null);
/// <summary>Shared admission and unchanged native pixel/quarter-turn path; no codec round trip.</summary>
internal static class CanvasPageRaster
{
    internal static CanvasRasterPlan Plan(OfdReader reader,CanvasPngOptions options,string format,string extension)
    {
        ArgumentNullException.ThrowIfNull(reader);var o=options;var count=o.PageIndexes?.Count??0;
        if(o.Background is not{}background||background.Alpha!=255)throw new NotSupportedException($"{format} export currently supports only opaque RGB8 backgrounds; transparency is unsupported.");
        if(count is<0 or>32||o.DocumentIndex<0||o.Rotation is not(0 or 90 or 180 or 270)||!Enum.IsDefined(o.IndexBase)||!double.IsFinite(o.PixelsPerMillimeter)||o.PixelsPerMillimeter is<.001 or>1000||o.MaxTotalPixels is<1 or>4*1024*1024||o.MaxOutputBytes is<1 or>32*1024*1024)throw new ArgumentException($"Invalid bounded {format} export options.");
        var selection=new int[count];for(var i=0;i<count;i++)selection[i]=o.PageIndexes![i];
        reader.RequireUnrestrictedPermissions(o.DocumentIndex,$"{format} page export");var pageCount=reader.GetPageCount(o.DocumentIndex);
        IReadOnlyList<StampOverlayItem>? stamps=null;
        if(reader.Root.Documents[o.DocumentIndex].Signatures!=null)
        {
            if(!o.FlattenSignatures)throw new NotSupportedException($"Signed OFD {format} export requires signature appearance handling.");
            stamps=SignatureStampOverlay.Load(reader,o.DocumentIndex);
        }
        if(selection.Length==0){if(pageCount>32)throw new InvalidDataException($"{format} export occurrence limit32 exceeded.");selection=Enumerable.Range(0,pageCount).ToArray();}
        if(selection.Any(p=>p<0||p>=pageCount))throw new ArgumentOutOfRangeException(nameof(options),$"{format} page index outside selected document.");
        if(reader.GetDocument(o.DocumentIndex).CustomTags!=null&&!o.OmitCustomTags)throw new NotSupportedException($"{format} snapshots cannot preserve document business tags; export requires an untagged source.");
        var density=(uint)Math.Round(o.PixelsPerMillimeter*1000,MidpointRounding.AwayFromZero);
        var plan=new List<CanvasRasterPage>();var names=new HashSet<string>(StringComparer.Ordinal);long totalPixels=0;
        for(var i=0;i<selection.Length;i++)
        {
            var size=PageRasterizer.SizeAtPixelsPerMillimeter(reader.GetPageBox(selection[i]+1,o.DocumentIndex),o.PixelsPerMillimeter);
            totalPixels+=(long)size.Width*size.Height;if(totalPixels>o.MaxTotalPixels)throw new InvalidDataException($"{format} aggregate pixel budget exceeded before rendering.");
            var name="page-"+(o.IndexBase==ImageIndexBase.Page?selection[i]:i).ToString(System.Globalization.CultureInfo.InvariantCulture)+extension;
            if(!names.Add(name))throw new ArgumentException($"Duplicate PAGE filename; use Sequence naming to retain repeated pages.");plan.Add(new(selection[i],size.Width,size.Height,name));
        }
        return new(plan.AsReadOnly(),background,density,stamps);
    }
    internal static (byte[] Pixels,int Width,int Height) Render(OfdReader reader,CanvasRasterPage p,CanvasPngOptions o,Rgba background,IReadOnlyList<StampOverlayItem>? stamps=null)
    {
            var pixels=PageRasterizer.RenderAtPixelsPerMillimeterOnBackground(reader,p.Page+1,o.PixelsPerMillimeter,background,o.DocumentIndex,allowSignedContent:o.FlattenSignatures);var width=p.Width;var height=p.Height;
            if(stamps is { Count: > 0 })
            {
                var doc=reader.GetDocument(o.DocumentIndex);
                var pageBox=reader.GetPageBox(p.Page+1,o.DocumentIndex);
                SignatureStampOverlay.CompositeOnRgb(pixels,width,height,pageBox,o.PixelsPerMillimeter,stamps,doc.Pages[p.Page].Id);
            }
            if(o.Rotation!=0)
            {
                var rotated=new byte[pixels.Length];var outputWidth=o.Rotation is 90 or 270?height:width;
                for(var y=0;y<height;y++)for(var x=0;x<width;x++)
                {
                    var(dx,dy)=o.Rotation switch{90=>(height-1-y,x),180=>(width-1-x,height-1-y),_=>(y,width-1-x)};
                    pixels.AsSpan((y*width+x)*3,3).CopyTo(rotated.AsSpan((dy*outputWidth+dx)*3,3));
                }
                pixels=rotated;if(o.Rotation is 90 or 270)(width,height)=(height,width);
            }
        return(pixels,width,height);
    }
}
