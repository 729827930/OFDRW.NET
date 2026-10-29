namespace Ofdrw.Core;

/// <summary>Selected numeric source-over policy in the declared RGB blend space.
/// Preserve the two byte factors until normalization; quantize only final RGB output.
/// This does not implement isolated group opacity or ICC/linear-light conversion.</summary>
public static class OpacityMath
{
    public const int ProductScale=255*255;
    public static int Product(byte colorAlpha,byte objectAlpha)=>colorAlpha*objectAlpha;
    public static double Normalize(int product)
    {if(product is <0 or >ProductScale)throw new ArgumentOutOfRangeException(nameof(product));return product/(double)ProductScale;}
    public static byte Quantize(double channel)
    {if(!double.IsFinite(channel))throw new InvalidDataException("Nonfinite composed channel.");return(byte)Math.Clamp(Math.Round(channel,MidpointRounding.AwayFromZero),0,255);}
}
