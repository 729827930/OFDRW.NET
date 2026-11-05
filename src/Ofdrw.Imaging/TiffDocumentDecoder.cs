namespace Ofdrw.Imaging;

public sealed record TiffDocumentLimits(TiffDecodeLimits? PageLimits=null,int MaxPages=64,long MaxTotalPixels=16*1024*1024,long MaxTotalWork=512L*1024*1024);
/// <summary>One-based physical IFD order; declared PageNumber is optional zero-based metadata, not a sort key.</summary>
public sealed record TiffDocumentPage(int Index,int? PageNumber,int? DeclaredPageCount,TiffDecodedImage Image);
public sealed record TiffDecodedDocument(IReadOnlyList<TiffDocumentPage> Pages,long Pixels,long WorkUnits);

public static partial class TiffDecoder
{
    /// <summary>Decode the complete classic next-IFD chain, atomically returning all pages.
    /// Existing selected strip codecs only; no SubIFDs, thumbnails, masks, shared ranges,
    /// BigTIFF, tiles or external data. Declared page labels do not reorder the chain.</summary>
    public static TiffDecodedDocument DecodeDocument(ReadOnlySpan<byte> bytes,TiffDocumentLimits? limits=null)
    {
        var l=limits??new();var page=l.PageLimits??new();
        if(l.MaxPages is <1 or >64||l.MaxTotalPixels is <1 or >16*1024*1024||l.MaxTotalWork is <1 or >512L*1024*1024)throw new ArgumentOutOfRangeException(nameof(limits));
        // Validate the caller's page limits before clamping to remaining totals.
        if(page.MaxBytes is <1 or >32*1024*1024||page.MaxPixels is <1 or >4*1024*1024||page.MaxWork<=0||page.MaxEntries is <1 or >256||page.MaxStrips is <1 or >4096)throw new ArgumentOutOfRangeException(nameof(limits));
        var pages=new List<TiffDocumentPage>();var visited=new HashSet<uint>();var ranges=new List<(int Start,int End)>();long pixels=0,work=0;uint? at=null;
        do
        {
            if(pages.Count>=l.MaxPages)throw new InvalidDataException("TIFF document page count exceeded.");
            if(at is{}offset&&!visited.Add(offset))throw new InvalidDataException("TIFF cyclic/repeated IFD chain.");
            if(pixels>=l.MaxTotalPixels||work>=l.MaxTotalWork)throw new InvalidDataException("TIFF document aggregate pixel/work budget exhausted.");
            var parser=new Parser(bytes,page with{MaxPixels=(int)Math.Min(page.MaxPixels,l.MaxTotalPixels-pixels),MaxWork=Math.Min(page.MaxWork,l.MaxTotalWork-work)},ranges);
            var image=parser.Decode(at,document:true);pixels+=(long)image.Width*image.Height;work+=image.WorkUnits;
            if(!at.HasValue)visited.Add(parser.CurrentIfd);
            pages.Add(new(pages.Count+1,parser.PageNumber,parser.DeclaredPages,image));at=parser.NextIfd;
        }while(at!=0);
        return new(pages.AsReadOnly(),pixels,work);
    }
}
