using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;

namespace Ofdrw.Writer;

public sealed partial class FixedDocumentBuilder
{
    internal SfntFont RequireGlyphMappingFont(OfdId id)=>fontMetrics.TryGetValue(id,out var font)?font:throw new NotSupportedException("Explicit glyph transforms require this writer's embedded font; no system font fallback.");
}
public sealed partial class FixedPageBuilder
{
    /// <summary>Replace/clear the last direct TextObject's explicit glyph declarations.
    /// Preserve its Unicode, coordinates, styles and IDs. Positions/advances remain caller-owned;
    /// no shaping, automatic replacement-font mapping or redaction is performed.</summary>
    public FixedPageBuilder SetLastTextGlyphTransforms(IEnumerable<OfdGlyphTransform> transforms)
    {
        ArgumentNullException.ThrowIfNull(transforms);
        if(objects.Count==0||objects[^1].Name!=OfdXml.Namespace+"TextObject")throw new InvalidOperationException("Select a direct last TextObject before setting glyph transforms.");
        var values=transforms.Take(1025).ToArray();if(values.Length>1024||values.Any(t=>t==null)||values.Sum(t=>t.GlyphCount)>16384)throw new InvalidDataException("Writer glyph declaration/count budget exceeded.");
        _=XmlSnapshot.Measure(objects[^1],65536,1024*1024,32);var candidate=new XElement(objects[^1]);candidate.Elements(OfdXml.Namespace+"CGTransform").Remove();
        var first=candidate.Element(OfdXml.Namespace+"TextCode")??throw new InvalidDataException("TextObject has no TextCode.");first.AddBeforeSelf(values.Select(t=>t.ToXml()));_=XmlSnapshot.Measure(candidate,65536,1024*1024,32);
        if(values.Length>0){var font=document.RequireGlyphMappingFont(OfdId.Parse(candidate.RequireAttribute("Font")));var maps=TextGlyphMappings.Read(candidate,font.GlyphCount);foreach(var map in maps.Values)if(map.Expansion!=null){if(TextOrientation.Parse((string?)candidate.Attribute("CharDirection"))!=0||TextOrientation.ParseReading((string?)candidate.Attribute("ReadDirection"))!=0)throw new NotSupportedException("Expanded scalar requires horizontal directions.");var size=OfdXml.ParseNumber(candidate.RequireAttribute("Size"));var scale=candidate.Attribute("HScale")is{}h?OfdXml.ParseNumber(h.Value):1;map.ExpansionAdvance(id=>font.GetGlyphMetrics(id).AdvanceWidth*(size/font.UnitsPerEm)*scale);}}
        objects[^1]=candidate;return this;
    }
}
public sealed partial class FixedBlockBuilder
{
    public FixedBlockBuilder SetLastTextGlyphTransforms(IEnumerable<OfdGlyphTransform> transforms){page.SetLastTextGlyphTransforms(transforms);return this;}
}
public sealed partial class FixedCompositeBuilder
{
    public FixedCompositeBuilder SetLastTextGlyphTransforms(IEnumerable<OfdGlyphTransform> transforms){page.SetLastTextGlyphTransforms(transforms);return this;}
}
