using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>One optional Annot.Parameters entry. Values are opaque metadata and are never interpreted, drawn or executed.</summary>
public sealed record AnnotationParameter(string Name,string Value);

/// <summary>Optional bounded Annot Subtype/Parameters preservation. Upstream Annot carries these optional fields
/// for every annotation type; this port keeps their lexical XML without inferring appearance, hit or signature semantics.</summary>
internal static class AnnotationExtras
{
    internal const int MaxParameters=64,MaxSubtype=256,MaxName=256,MaxValue=4096,MaxNameCharacters=8192,MaxValueCharacters=32768;
    internal static void Validate(XElement annot)
    {
        if(annot.Name!=OfdXml.Namespace+"Annot")throw new InvalidDataException("Expected Annot.");
        if(annot.Attribute("Subtype")is{}subtype)
        {
            if(subtype.Name.Namespace!=XNamespace.None)throw new NotSupportedException("Annotation Subtype must be an unqualified attribute.");
            if(subtype.Value.Length is <1 or >MaxSubtype)throw new InvalidDataException("Annotation Subtype length is invalid.");
            XmlConvert.VerifyXmlChars(subtype.Value);
        }
        if(annot.Element(OfdXml.Namespace+"Parameters")is not{}parameters)return;
        if(parameters.Attributes().Any(a=>!a.IsNamespaceDeclaration))throw new NotSupportedException("Annotation Parameters has unsupported attributes.");
        if(parameters.Nodes().OfType<XText>().Any(t=>!string.IsNullOrWhiteSpace(t.Value)))throw new NotSupportedException("Annotation Parameters cannot contain direct text.");
        var items=parameters.Elements().ToArray();
        if(items.Length>MaxParameters)throw new InvalidDataException("Annotation Parameter count exceeds64.");
        if(items.Any(e=>e.Name!=OfdXml.Namespace+"Parameter"))throw new NotSupportedException("Annotation Parameters accepts Parameter children only.");
        var names=new HashSet<string>(StringComparer.Ordinal);long nameCharacters=0,valueCharacters=0;
        foreach(var item in items)
        {
            var attributes=item.Attributes().Where(a=>!a.IsNamespaceDeclaration).ToArray();
            if(attributes.Length!=1||attributes[0].Name!=XNamespace.None+"Name")throw new NotSupportedException("Annotation Parameter requires exactly one Name attribute.");
            var name=attributes[0].Value;if(name.Length is <1 or >MaxName||!names.Add(name))throw new InvalidDataException("Annotation Parameter Name is empty/overlong/duplicate.");
            XmlConvert.VerifyXmlChars(name);
            if(item.HasElements)throw new NotSupportedException("Annotation Parameter value cannot contain elements.");
            var value=item.Value;if(value.Length>MaxValue)throw new InvalidDataException("Annotation Parameter value exceeds4096 UTF16 units.");
            XmlConvert.VerifyXmlChars(value);
            nameCharacters+=name.Length;valueCharacters+=value.Length;
            if(nameCharacters>MaxNameCharacters||valueCharacters>MaxValueCharacters)throw new InvalidDataException("Annotation Parameters aggregate budget exceeded.");
        }
    }
}
