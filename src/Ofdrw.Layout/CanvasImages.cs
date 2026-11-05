using Ofdrw.Core;
using Ofdrw.Imaging;
using Ofdrw.Writer;

namespace Ofdrw.Layout;

/// <summary>Integer source pixels, never millimetres; complete in-image rectangle only.</summary>
public readonly record struct ImagePixelBox(int X,int Y,int Width,int Height);
public sealed record CanvasImageLimits(int MaxDecodeAttempts=64,long MaxInputBytes=32*1024*1024,long MaxSourcePixels=4*1024*1024,long MaxCropPixels=4*1024*1024,int MaxStoredBytes=16*1024*1024,long MaxWork=64*1024*1024);
public sealed record CanvasImageUsage(int DecodeAttempts,int PaintedImages,long InputBytes,long SourcePixels,long CropPixels,long StoredBytes,long Work);
public sealed class CanvasImagePaint
{
    public Box Boundary {get;}
    public Box Destination {get;}
    public ImagePixelBox SourcePixels {get;}
    public GraphicStyle Style {get;}
    public int PixelWidth=>SourcePixels.Width;
    public int PixelHeight=>SourcePixels.Height;
    internal readonly byte[] Bytes;
    internal readonly PathData? ClipPath;
    internal CanvasImagePaint(Box boundary,Box destination,ImagePixelBox source,GraphicStyle style,byte[] bytes,PathData? clip)
        =>(Boundary,Destination,SourcePixels,Style,Bytes,ClipPath)=(boundary,destination,source,style,bytes,clip);
    public byte[] GetPngBytes()=>(byte[])Bytes.Clone();
}
/// <summary>Exactly one immutable path/image/text snapshot, in actual paint order.</summary>
public sealed class CanvasDrawingPaint
{
    public CanvasPathPaint? Path {get;}
    public CanvasImagePaint? Image {get;}
    public CanvasTextPaint? Text {get;}
    internal CanvasDrawingPaint(CanvasPathPaint path)=>Path=path;
    internal CanvasDrawingPaint(CanvasImagePaint image)=>Image=image;
    internal CanvasDrawingPaint(CanvasTextPaint text)=>Text=text;
}

public sealed partial class VectorCanvas
{
    private readonly CanvasImageLimits imageLimits=new();
    private readonly List<CanvasImagePaint> imagePaints=[];
    private enum PaintKind { Path,Image,Text }
    private readonly List<(PaintKind Kind,int Index)> drawingOrder=[];
    private int imageAttempts;
    private long imageInputs,imageSources,imageCrops,imageStored,imageWork;
    public CanvasImageUsage ImageUsage=>new(imageAttempts,imagePaints.Count,imageInputs,imageSources,imageCrops,imageStored,imageWork);
    /// <summary>Old two-argument constructor and path-only Usage remain unchanged.</summary>
    public VectorCanvas(Box viewport,VectorCanvasLimits? limits,CanvasImageLimits imageLimits):this(viewport,limits)
    {
        ArgumentNullException.ThrowIfNull(imageLimits);
        if(imageLimits.MaxDecodeAttempts is<1 or>64||imageLimits.MaxInputBytes is<1 or>32*1024*1024||imageLimits.MaxSourcePixels is<1 or>4*1024*1024||imageLimits.MaxCropPixels is<1 or>4*1024*1024||imageLimits.MaxStoredBytes is<1 or>16*1024*1024||imageLimits.MaxWork is<1 or>64*1024*1024)throw new ArgumentOutOfRangeException(nameof(imageLimits));
        this.imageLimits=imageLimits;
    }
    private void ImageCharge(long n)
    {if(n<0||n>imageLimits.MaxWork-imageWork)throw new InvalidDataException("Canvas image work budget exceeded.");imageWork+=n;}
    public VectorCanvas DrawImage(FlowImageAsset image,Box destination)
    {Begin();ArgumentNullException.ThrowIfNull(image);return DrawImageCore(image,new(0,0,image.PixelWidth,image.PixelHeight),destination);}
    /// <summary>Crop supported PNG/JPEG/BMP/static GIF/TIFF decoded RGBA8 samples without resampling, then map the unit image
    /// through destination millimetres and current CTM. Capture Alpha and prior polygon Clip;
    /// path construction/pen state stay unchanged. Each admitted decode attempt reserves full source decode
    /// and crop work; no cache credit. Invalid geometry does not add a paint.</summary>
    public VectorCanvas DrawImage(FlowImageAsset image,ImagePixelBox source,Box destination)
    {Begin();return DrawImageCore(image,source,destination);}
    private VectorCanvas DrawImageCore(FlowImageAsset image,ImagePixelBox source,Box destination)
    {
        ArgumentNullException.ThrowIfNull(image);
        if(image.Format is not("PNG"or"JPEG"or"BMP"or"GIF"or"TIFF"))throw new NotSupportedException("Unsupported Canvas raster asset format.");
        if(source.X<0||source.Y<0||source.Width<1||source.Height<1||(long)source.X+source.Width>image.PixelWidth||(long)source.Y+source.Height>image.PixelHeight)throw new ArgumentOutOfRangeException(nameof(source),"Canvas source pixels must be a positive complete in-image rectangle.");
        destination.Validate();if(destination.Width<=0||destination.Height<=0)throw new ArgumentException("Canvas destination needs positive millimetre dimensions.");
        foreach(var n in new[]{destination.X,destination.Y,destination.Width,destination.Height,destination.X+destination.Width,destination.Y+destination.Height})Coordinate(n);
        var matrix=new AffineMatrix(destination.Width,0,0,destination.Height,destination.X,destination.Y).Then(state.Transform);CheckMatrix(matrix);
        foreach(var p in new[]{new Point(0,0),new Point(1,0),new Point(1,1),new Point(0,1)}){var t=matrix.Transform(p);Coordinate(t.X);Coordinate(t.Y);}
        var clips=state.ClipPath?.Commands.Count??0;
        if(drawingOrder.Count>=limits.MaxPaints||clips>limits.MaxStoredPaintCommands-storedCommands)throw new InvalidDataException("Canvas mixed paint/clip storage bound exceeded.");
        var sourcePixels=(long)image.PixelWidth*image.PixelHeight;var cropPixels=(long)source.Width*source.Height;
        if(imageAttempts>=imageLimits.MaxDecodeAttempts||image.Bytes.Length>imageLimits.MaxInputBytes-imageInputs||sourcePixels>imageLimits.MaxSourcePixels-imageSources||cropPixels>imageLimits.MaxCropPixels-imageCrops)throw new InvalidDataException("Canvas image attempt/input/pixel budget exceeded before decode.");
        Charge(2L*clips+1);ImageCharge(image.Bytes.Length+sourcePixels*4+cropPixels*8);
        imageAttempts++;imageInputs+=image.Bytes.Length;imageSources+=sourcePixels;imageCrops+=cropPixels;
        var decoded=DecodeCanvasImage(image,sourcePixels);var rgba=new byte[checked((int)cropPixels*4)];
        for(var y=0;y<source.Height;y++)decoded.Rgba.AsSpan(((y+source.Y)*decoded.Width+source.X)*4,source.Width*4).CopyTo(rgba.AsSpan(y*source.Width*4));
        var encoded=PngEncoder.EncodeRgba(source.Width,source.Height,rgba);ImageCharge(encoded.Length);
        if(encoded.Length>imageLimits.MaxStoredBytes-imageStored)throw new InvalidDataException("Canvas stored image byte budget exceeded.");
        var style=new GraphicStyle(Transform:matrix,Alpha:state.Alpha,Clips:state.Clip);
        var paint=new CanvasImagePaint(viewport,destination,source,style,encoded,state.ClipPath);
        drawingOrder.Add((PaintKind.Image,imagePaints.Count));imagePaints.Add(paint);imageStored+=encoded.Length;storedCommands+=clips;return this;
    }
    private (int Width,int Height,byte[] Rgba) DecodeCanvasImage(FlowImageAsset image,long sourcePixels)
    {
        // Preserve the original PNG path and its established accounting/output bytes.
        if(image.Format=="PNG"){var png=PngImage.Decode(image.Bytes);return(png.Width,png.Height,png.Rgba);}
        var allowance=imageLimits.MaxWork-imageWork;if(allowance<=0)throw new InvalidDataException("Canvas raster decode work budget exhausted.");
        // Reserve before calling a codec. A failed attempt keeps its full bounded reservation;
        // only successful decoding refunds unused work. No retry or asset-cache credit.
        ImageCharge(allowance);(int Width,int Height,byte[] Rgba,long Work) result;
        switch(image.Format)
        {
            case"JPEG":{var d=JpegDecoder.Decode(image.Bytes,new(MaxBytes:image.Bytes.Length,MaxPixels:(int)sourcePixels,MaxCoefficientBytes:32*1024*1024,MaxWork:allowance));result=(d.Width,d.Height,d.Rgba,d.WorkUnits);break;}
            case"BMP":{var d=BmpDecoder.Decode(image.Bytes,new(MaxBytes:image.Bytes.Length,MaxPixels:(int)sourcePixels,MaxWork:allowance));result=(d.Width,d.Height,d.Rgba,d.WorkUnits);break;}
            case"GIF":{var d=GifDecoder.Decode(image.Bytes,new(MaxBytes:image.Bytes.Length,MaxPixels:(int)sourcePixels,MaxWork:allowance));result=(d.Width,d.Height,d.Rgba,d.WorkUnits);break;}
            case"TIFF":{var d=TiffDecoder.Decode(image.Bytes,new(MaxBytes:image.Bytes.Length,MaxPixels:(int)sourcePixels,MaxWork:allowance));result=(d.Width,d.Height,d.Rgba,d.WorkUnits);break;}
            default:throw new NotSupportedException("Unsupported Canvas raster codec.");
        }
        if(result.Width!=image.PixelWidth||result.Height!=image.PixelHeight)throw new InvalidDataException("Canvas asset dimensions changed during decode.");
        imageWork-=allowance-result.Work;return(result.Width,result.Height,result.Rgba);
    }
    public IReadOnlyList<CanvasDrawingPaint> BuildDrawing()
    {
        Begin();Charge(drawingOrder.Count);var items=new List<CanvasDrawingPaint>(drawingOrder.Count);
        foreach(var entry in drawingOrder)items.Add(entry.Kind switch{PaintKind.Image=>new CanvasDrawingPaint(imagePaints[entry.Index]),PaintKind.Text=>new CanvasDrawingPaint(textPaints[entry.Index]),_=>new CanvasDrawingPaint(paints[entry.Index])});
        return items.AsReadOnly();
    }
    /// <summary>Append one detached ordered group inside an existing structural block.
    /// Coordinates remain page-local; the target block adds no transform/style scope.
    /// Resource registrations and ID gaps are not a whole-writer transaction.</summary>
    public VectorCanvas DrawToBlock(FixedBlockBuilder block)
    {
        Begin();ArgumentNullException.ThrowIfNull(block);
        return DrawMixedTo(content=>block.AddBlock(content));
    }
    /// <summary>Record one detached ordered group in a reusable vector resource.
    /// Canvas Boundary and CTMs stay literal in resource-local coordinates; nominal
    /// resource clipping and existing Composite depth/leaf limits still apply.
    /// Does not add group opacity, auto-fit, caller resource IDs or a cross-document cache.</summary>
    public VectorCanvas DrawToComposite(FixedCompositeBuilder composite)
    {
        Begin();ArgumentNullException.ThrowIfNull(composite);
        return DrawMixedTo(content=>composite.AddBlock(content));
    }
    private VectorCanvas DrawMixedTo(Action<Action<FixedBlockBuilder>> append)
    {
        Charge(drawingOrder.Count);ReserveWriterAppend(paints);
        foreach(var image in imagePaints)
        {
            long characters=1024;var m=image.Style.Transform!.Value;
            foreach(var n in new[]{viewport.X,viewport.Y,viewport.Width,viewport.Height,m.A,m.B,m.C,m.D,m.E,m.F})ReserveNumberSpelling(n,ref characters);
            if(image.ClipPath is{}clip){characters+=512;ReservePathSpelling(clip,ref characters);}
            Charge(8*characters);ImageCharge(image.Bytes.Length);
        }
        ReserveTextWriterAppend();
        // The writer's detached block commits ordered leaves together. Resource IDs and
        // unlinked binary registrations may remain after exceptional writer failure.
        if(drawingOrder.Count==0)return this;
        append(block=>
        {
            var fontIds=new Dictionary<CanvasFontAsset,OfdId>();
            foreach(var entry in drawingOrder)
                if(entry.Kind==PaintKind.Image){var p=imagePaints[entry.Index];block.AddEncodedImage(p.Bytes,"PNG",p.Boundary,p.Style);}
                else if(entry.Kind==PaintKind.Text)
                {
                    var p=textPaints[entry.Index];
                    if(!fontIds.TryGetValue(p.Font,out var id)){id=block.RegisterEmbeddedFont(p.Font.Name,p.Font.Bytes);fontIds.Add(p.Font,id);}
                    block.AddPositionedText(p.Value,p.Boundary,id,p.Size,p.Origin,p.DeltaX,p.DeltaY,readDirection:p.ReadDirection,charDirection:p.CharDirection,style:p.Style);
                }
                else{var p=paints[entry.Index];block.AddPath(p.Path,p.Boundary,p.Stroke,p.Fill,p.StrokeColor,p.FillColor,p.Style,p.EvenOdd);}
        });return this;
    }
}
