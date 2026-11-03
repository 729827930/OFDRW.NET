using Ofdrw.Core;

namespace Ofdrw.Layout;

public sealed record FlowImageBlockTrace(int Page,int Block,Box Content,int PixelWidth,int PixelHeight,FlowAlignment Alignment);

public sealed partial class FlowDocument
{
    private sealed record ImageBlock(FlowImageAsset Asset,double X,double Width,double Height,FlowAlignment Alignment,double After):Block;

    /// <summary>One unsplit, row-exclusive image with independent explicit millimetre dimensions.
    /// Alignment follows the pinned single-element AFloat placement, without side-by-side floats.
    /// Both dimensions must fit the body; no implicit fit, clipping, natural size or aspect correction.
    /// An immutable asset can share its resource with table and positioned images.</summary>
    public FlowDocument AddImageBlock(FlowImageAsset asset,double width,double height,FlowAlignment alignment=FlowAlignment.Left,double after=2)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if(!Enum.IsDefined(alignment)||new[]{width,height,after}.Any(v=>!double.IsFinite(v))||width is <.001 or >5000||height is <.001 or >5000||after is <0 or >5000)
            throw new ArgumentException("Flow image block requires valid alignment, finite dimensions0.001..5000mm and After0..5000mm.");
        foreach(var value in new[]{page.Width,page.Height,page.Left,page.Right,page.Top,page.Bottom,width,height,after})
            if((double)PositionedNumber(value)!=value)throw new NotSupportedException("Flow image block geometry must retain its exact decimal wire spelling.");
        var bodyWidth=PositionAdd(PositionAdd(PositionedNumber(page.Width),-PositionedNumber(page.Left)),-PositionedNumber(page.Right));
        var bodyHeight=PositionAdd(PositionAdd(PositionedNumber(page.Height),-PositionedNumber(page.Top)),-PositionedNumber(page.Bottom));
        var w=PositionedNumber(width);var h=PositionedNumber(height);
        if(w>bodyWidth||h>bodyHeight)throw new NotSupportedException("Explicit image block exceeds the fresh body; no implicit resize or clipping.");
        var free=PositionAdd(bodyWidth,-w);var offset=alignment switch{FlowAlignment.Center=>free/2,FlowAlignment.Right=>free,_=>0};
        if(alignment==FlowAlignment.Center&&PositionFixed(offset)*2!=PositionFixed(free))throw new NotSupportedException("Image center cannot retain exact decimal precision.");
        var x=PositionOutput(PositionAdd(PositionedNumber(page.Left),offset));
        if(blocks.Count>=limits.MaxBlocks||imageCount>=limits.MaxImages||asset.Bytes.Length>limits.MaxBinaryBytes-binaryBytes||
            (long)asset.PixelWidth*asset.PixelHeight>8*1024*1024-imagePixels)
            throw new InvalidDataException("Flow image block source block/count/byte/pixel budget exceeded.");
        Add(new ImageBlock(asset,x,width,height,alignment,after));
        binaryBytes+=asset.Bytes.Length;imagePixels+=(long)asset.PixelWidth*asset.PixelHeight;imageCount++;return this;
    }
    private sealed partial class Engine
    {
        private readonly List<FlowImageBlockTrace> imageBlocks=[];
        private void DrawImageBlock(ImageBlock image,int block)
        {
            Charge(1);var h=PositionedNumber(image.Height);var bottom=PositionAdd(PositionedNumber(owner.page.Height),-PositionedNumber(owner.page.Bottom));
            // Exact serialized placement, independent of the legacy float fit tolerance.
            if(pages==0||pageBreakPending||PositionAdd(PositionedNumber(y),h)>bottom)NewPage();
            var top=PositionedNumber(y);var end=PositionAdd(top,h);var yy=PositionOutput(top);
            var x=PositionedNumber(image.X);var right=PositionAdd(PositionedNumber(owner.page.Width),-PositionedNumber(owner.page.Right));
            if(top<PositionedNumber(owner.page.Top)||end>bottom||x<PositionedNumber(owner.page.Left)||PositionAdd(x,PositionedNumber(image.Width))>right)
                throw new NotSupportedException("Serialized explicit image block exceeds the body.");
            EmittedImage(image.Asset.PixelWidth,image.Asset.PixelHeight);
            if(!cellImages.TryGetValue(image.Asset,out var id))
            {Charge(image.Asset.Bytes.Length);id=writer.AddEncodedImage(image.Asset.Bytes,image.Asset.Format);cellImages.Add(image.Asset,id);}
            var box=new Box(image.X,yy,image.Width,image.Height);current.AddImage(id,box);
            imageBlocks.Add(new(pages,block,box,image.Asset.PixelWidth,image.Asset.PixelHeight,image.Alignment));
            y=PositionOutput(Math.Min(bottom,PositionAdd(end,PositionedNumber(image.After))));
        }
    }
}
