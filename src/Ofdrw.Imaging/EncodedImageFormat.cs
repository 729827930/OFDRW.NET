namespace Ofdrw.Imaging;

/// <summary>Codec identity for supported encoded page images, independent of resource ID/path caching.</summary>
public static class EncodedImageFormat
{
    public static string? Normalize(string? declared)
    {
        var format=declared?.ToUpperInvariant();
        return format switch {null=>null,"JPG"=>"JPEG","TIF"=>"TIFF","JPEG2000" or "JPX"=>"JP2","JBIG2"=>"JB2","PNG" or "JPEG" or "BMP" or "GIF" or "TIFF" or "JP2" or "J2K" or "JB2"=>format,_=>throw new NotSupportedException("Declared image format is unsupported.")};
    }
    public static string Detect(ReadOnlySpan<byte> bytes)
    {
        if(bytes.StartsWith(new byte[]{137,80,78,71,13,10,26,10}))return "PNG";
        if(bytes.StartsWith(new byte[]{255,216}))return "JPEG";
        if(bytes.StartsWith("BM"u8))return "BMP";
        if(bytes.StartsWith("GIF87a"u8)||bytes.StartsWith("GIF89a"u8))return "GIF";
        if(bytes.StartsWith("II*\0"u8)||bytes.StartsWith("MM\0*"u8)||bytes.StartsWith("II+\0"u8)||bytes.StartsWith("MM\0+"u8))return "TIFF";
        if(bytes.StartsWith(new byte[]{0x00,0x00,0x00,0x0C,0x6A,0x50,0x20,0x20,0x0D,0x0A,0x87,0x0A}))return "JP2";
        if(bytes.StartsWith(new byte[]{0xFF,0x4F,0xFF,0x51}))return "J2K";
        if(bytes.StartsWith(Jbig2Decoder.FileSignature))return "JB2";
        throw new NotSupportedException("Image format is unsupported; selected PNG/JPEG/BMP/GIF/TIFF/JP2/J2K/JB2 are implemented.");
    }
    public static void Validate(string? declared,string actual)
    {if(Normalize(declared)is{}format&&format!=actual)throw new InvalidDataException("Image bytes do not match declared Format.");}
}
