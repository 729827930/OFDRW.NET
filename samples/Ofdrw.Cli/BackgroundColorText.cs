using System.Globalization;
using Ofdrw.Core;

internal static class BackgroundColorText
{
    internal static Rgba Parse(string text)
    {
        if(text=="transparent")throw new NotSupportedException("Transparent backgrounds are unsupported; choose an opaque RRGGBB color.");
        if(text.Length==7&&text[0]=='#')text=text[1..];
        if(text.Length!=6||text.Any(c=>!char.IsAsciiHexDigit(c)))throw new ArgumentException("Background must be six RGB hexadecimal digits, optionally prefixed by #; alpha is unsupported.");
        return new(byte.Parse(text.AsSpan(0,2),NumberStyles.HexNumber,CultureInfo.InvariantCulture),byte.Parse(text.AsSpan(2,2),NumberStyles.HexNumber,CultureInfo.InvariantCulture),byte.Parse(text.AsSpan(4,2),NumberStyles.HexNumber,CultureInfo.InvariantCulture));
    }
}
