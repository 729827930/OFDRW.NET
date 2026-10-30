using Ofdrw.Graphics;

namespace Ofdrw.Layout;

/// <summary>Caller-owned image bytes are snapshotted after actual bounded PNG/JPEG/BMP/GIF/TIFF decoding.
/// No paths, external fetch, font lookup or payload execution. Share one immutable asset across cells.</summary>
public sealed class FlowImageAsset
{
    internal readonly byte[] Bytes;
    internal readonly string Format;
    public int PixelWidth {get;}
    public int PixelHeight {get;}
    public FlowImageAsset(ReadOnlySpan<byte> encoded)
    {
        if(encoded.Length>32*1024*1024)throw new InvalidDataException("Flow image asset byte budget exceeded.");
        if(encoded.StartsWith(new byte[]{255,216}))
        {var d=Ofdrw.Imaging.JpegDecoder.Decode(encoded,new(MaxPixels:4*1024*1024));PixelWidth=d.Width;PixelHeight=d.Height;Format="JPEG";}
        else if(encoded.StartsWith("BM"u8))
        {var d=Ofdrw.Imaging.BmpDecoder.Decode(encoded);PixelWidth=d.Width;PixelHeight=d.Height;Format="BMP";}
        else if(encoded.StartsWith("GIF87a"u8)||encoded.StartsWith("GIF89a"u8))
        {var d=Ofdrw.Imaging.GifDecoder.Decode(encoded);PixelWidth=d.Width;PixelHeight=d.Height;Format="GIF";}
        else if(encoded.StartsWith("II"u8)||encoded.StartsWith("MM"u8))
        {var d=Ofdrw.Imaging.TiffDecoder.Decode(encoded);PixelWidth=d.Width;PixelHeight=d.Height;Format="TIFF";}
        else
        {var d=PngImage.Decode(encoded);PixelWidth=d.Width;PixelHeight=d.Height;Format="PNG";}
        Bytes=encoded.ToArray();
    }
}

/// <summary>Explicit positive width and height in millimetres, independently specified as upstream Cell.
/// Aspect ratio may deliberately change. No implicit natural sizing, fit, cropping or clipping.</summary>
public sealed record FlowCellImage(FlowImageAsset Asset,double Width,double Height,FlowAlignment Alignment=FlowAlignment.Left);
