namespace Ofdrw.Converter;

/// <summary>Compatibility metadata API. Read performs structural validation only; exporters use JpegDecoder for actual decoding.</summary>
public sealed record JpegImageInfo(int Width,int Height,int Components,int? ColorTransform)
{
    public static JpegImageInfo Read(ReadOnlySpan<byte> bytes)
    {
        var info=Ofdrw.Imaging.JpegImageInfo.Read(bytes);
        return new(info.Width,info.Height,info.Components,info.ColorTransform);
    }
}
