namespace Ofdrw.Imaging;

/// <summary>Codec identity for supported encoded page images, independent of resource ID/path caching.</summary>
public static class EncodedImageFormat
{
    public static string? Normalize(string? declared)
    {
        var format=declared?.ToUpperInvariant();
        return format switch {null=>null,"JPG"=>"JPEG","TIF"=>"TIFF","PNG" or "JPEG" or "BMP" or "GIF" or "TIFF"=>format,_=>throw new NotSupportedException("Declared image format is unsupported.")};
    }
    public static string Detect(ReadOnlySpan<byte> bytes)
    {
        if(bytes.StartsWith(new byte[]{137,80,78,71,13,10,26,10}))return "PNG";
        if(bytes.StartsWith(new byte[]{255,216}))return "JPEG";
        if(bytes.StartsWith("BM"u8))return "BMP";
        if(bytes.StartsWith("GIF87a"u8)||bytes.StartsWith("GIF89a"u8))return "GIF";
        if(bytes.StartsWith("II*\0"u8)||bytes.StartsWith("MM\0*"u8)||bytes.StartsWith("II+\0"u8)||bytes.StartsWith("MM\0+"u8))return "TIFF";
        throw new NotSupportedException("Image format is unsupported; selected PNG/JPEG/BMP/GIF/TIFF are implemented.");
    }
    public static void Validate(string? declared,string actual)
    {if(Normalize(declared)is{}format&&format!=actual)throw new InvalidDataException("Image bytes do not match declared Format.");}
}
