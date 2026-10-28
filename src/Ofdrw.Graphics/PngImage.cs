namespace Ofdrw.Graphics;

/// <summary>Compatibility facade for the shared bounded PNG decoder. Returned pixels remain caller-owned.</summary>
public sealed record PngImage(int Width,int Height,byte[] Rgba)
{
    public static PngImage Decode(ReadOnlySpan<byte> bytes)
    {var decoded=Ofdrw.Imaging.PngImage.Decode(bytes);return new(decoded.Width,decoded.Height,decoded.Rgba);}
}
