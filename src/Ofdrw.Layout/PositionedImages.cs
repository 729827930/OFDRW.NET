using Ofdrw.Core;

namespace Ofdrw.Layout;

public sealed record FlowPositionedImageTrace(int Page,int Block,Box Content,int PixelWidth,int PixelHeight,byte Alpha);

public sealed partial class FlowDocument
{
    private sealed record PositionedImage(FlowImageAsset Asset,Box Content,byte Alpha):Block;

    /// <summary>Place immutable decoded image bytes on the current generated page.
    /// Width/height are independent millimetres, as pinned ImgRender (stretching is
    /// deliberate). No body advance, auto-fit, crop, rotation, border or external
    /// document overlay. Source pixel alpha and this separate object Alpha compose.</summary>
    public FlowDocument AddPositionedImage(FlowImageAsset asset,Box content,byte alpha=255)
    {
        ArgumentNullException.ThrowIfNull(asset);content.Validate();
        if(asset.Format is not("PNG" or "JPEG"))throw new NotSupportedException("Positioned images currently accept PNG/JPEG assets only; other existing Flow image modes are unchanged.");
        foreach(var value in new[]{content.X,content.Y,content.Width,content.Height})
            if((double)PositionedNumber(value)!=value)throw new NotSupportedException("Positioned image frame must round-trip exactly through its decimal wire domain.");
        if(content.X<0||content.Y<0||content.Width<.001||content.Height<.001||
            PositionFixed(PositionedNumber(content.X))+PositionFixed(PositionedNumber(content.Width))>PositionFixed(PositionedNumber(page.Width))||
            PositionFixed(PositionedNumber(content.Y))+PositionFixed(PositionedNumber(content.Height))>PositionFixed(PositionedNumber(page.Height)))
            throw new NotSupportedException("Positioned image must fit the physical page; no implicit clipping or fit.");
        if(blocks.Count>=limits.MaxBlocks||imageCount>=limits.MaxImages||asset.Bytes.Length>limits.MaxBinaryBytes-binaryBytes||
            (long)asset.PixelWidth*asset.PixelHeight>8*1024*1024-imagePixels)
            throw new InvalidDataException("Positioned image block/count/byte/pixel budget exceeded.");
        Add(new PositionedImage(asset,content,alpha));
        imageCount++;binaryBytes+=asset.Bytes.Length;imagePixels+=(long)asset.PixelWidth*asset.PixelHeight;
        return this;
    }

    private sealed partial class Engine
    {
        private readonly List<FlowPositionedImageTrace> positionedImages=[];
        private void DrawPositionedImage(PositionedImage image,int block)
        {
            Charge(1);EmittedImage(image.Asset.PixelWidth,image.Asset.PixelHeight);
            if(pages==0||pageBreakPending)NewPage();
            if(!cellImages.TryGetValue(image.Asset,out var id))
            {
                Charge(image.Asset.Bytes.Length);id=writer.AddEncodedImage(image.Asset.Bytes,image.Asset.Format);cellImages.Add(image.Asset,id);
            }
            current.AddImage(id,image.Content,new(Alpha:image.Alpha));
            positionedImages.Add(new(pages,block,image.Content,image.Asset.PixelWidth,image.Asset.PixelHeight,image.Alpha));
        }
    }
}
