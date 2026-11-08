using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>One bounded CLICK URI external object link. This port only reads, validates, reports and
/// emits the URL; it never resolves, opens, downloads or executes the target. No hit-region clipping,
/// script scheme or interactive behavior is implied.</summary>
public sealed record OfdExternalLink(OfdId ObjectId,Box Boundary,string Uri,string? Base,OfdLinkRegion? Region=null)
{
    public const int MaxReferenceLength=4096;
    public Box HitBox=>Region?.ToPageBox(Boundary)??Boundary;
    public static XElement Actions(string uri,string? baseUri=null,OfdLinkRegion? region=null)
    {
        Validate(uri,baseUri);
        return OfdXml.Element("Actions",OfdXml.Element("Action",new XAttribute("Event","CLICK"),region?.ToXml(),
            OfdXml.Element("URI",new XAttribute("URI",uri),baseUri is null?null:new XAttribute("Base",baseUri))));
    }
    /// <summary>Printable ASCII only; absolute http/https/mailto or a bounded relative reference.
    /// Optional Base must be absolute http/https. No javascript/data/file scheme and no
    /// protocol-relative reference is accepted.</summary>
    public static void Validate(string uri,string? baseUri)
    {
        ValidateReference(uri,"URI");
        if(baseUri is not null){ValidateReference(baseUri,"Base");var scheme=Scheme(baseUri);if(scheme is not("http" or "https"))throw new NotSupportedException("Object URI Base must be an absolute http or https reference.");}
        var uriScheme=Scheme(uri);
        if(uriScheme is not null&&uriScheme is not("http" or "https" or "mailto"))throw new NotSupportedException("Object URI scheme is unsupported; only http, https, mailto or a relative reference is accepted.");
        if(uriScheme is null&&uri.StartsWith("//",StringComparison.Ordinal))throw new NotSupportedException("Protocol-relative object URIs are unsupported.");
    }
    private static void ValidateReference(string value,string name)
    {
        if(value.Length is <1 or >MaxReferenceLength)throw new InvalidDataException($"Object {name} length is outside1..4096.");
        foreach(var c in value)if(c is <' ' or >'~')throw new NotSupportedException($"Object {name} must contain printable ASCII without controls.");
        if(char.IsWhiteSpace(value[0])||char.IsWhiteSpace(value[^1]))throw new NotSupportedException($"Object {name} cannot have surrounding whitespace.");
        if(name=="Base"&&value.Any(char.IsWhiteSpace))throw new NotSupportedException("Object Base cannot contain whitespace.");
        XmlConvert.VerifyXmlChars(value);
    }
    private static string? Scheme(string value)
    {
        var colon=value.IndexOf(':');if(colon<1)return null;
        for(var i=0;i<colon;i++){var c=value[i];if(i==0?!char.IsAsciiLetter(c):!(char.IsAsciiLetterOrDigit(c)||c is'+'or'-'or'.'))return null;}
        return value[..colon].ToLowerInvariant();
    }
}
