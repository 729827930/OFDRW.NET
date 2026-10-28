using System.Text;
using Ofdrw.Core;
using Ofdrw.Font;

namespace Ofdrw.Reader;

public sealed partial class OfdReader
{
    private readonly Dictionary<string,SfntFont> annotationFonts=new(StringComparer.Ordinal);
    private readonly Dictionary<(string Path,ushort Glyph),GlyphOutline> annotationOutlines=[];
    private long annotationFontBytes,annotationTextCharacters,annotationTextWork,annotationOutlineCommands;
    private void TextWork(long cost)
    {if(cost<0||cost>2*1024*1024-annotationTextWork)throw new InvalidDataException("Reader annotation text work budget exceeded.");annotationTextWork+=cost;}
    /// <summary>Measure/validate a plain text appearance against its existing embedded document font.
    /// Returns immutable horizontal scalar gaps; rejects missing glyphs, shaping and ink/advance overflow, even if hidden.</summary>
    public IReadOnlyList<double> MeasureAnnotationText(TextAnnotationDefinition definition,int documentIndex=0)
    {
        EnsureOpen();ArgumentNullException.ThrowIfNull(definition);definition.Validate();return ValidateAnnotationText(definition,null,GetResources(documentIndex));
    }
    private IReadOnlyList<double> ValidateAnnotationText(TextAnnotationDefinition definition,IReadOnlyList<double>? explicitSteps,ResourceCatalog catalog)
    {
        resourceBudget.Visit(1);TextWork(definition.Text.Length+1);
        if(definition.Text.Length>128*1024-annotationTextCharacters)throw new InvalidDataException("Reader annotation text character budget exceeded.");annotationTextCharacters+=definition.Text.Length;
        var resolved=catalog.Get(definition.Font);if(resolved.Descriptor.Kind!=ResourceKind.Font)throw new InvalidDataException("Text annotation Font must resolve to a Font resource.");
        var descriptor=resolved.Descriptor.ToXml();PathAnnotation.Check(descriptor,"ID FontName FamilyName","FontFile");if(resolved.DataPath==null)throw new NotSupportedException("Text annotations require an embedded font; system fallback is unsupported.");PathAnnotation.Check(descriptor.RequireElement("FontFile"),"","",true);
        var path=resolved.DataPath??throw new NotSupportedException("Text annotations require an embedded font; system font fallback is unsupported.");
        // Validate every alias before consulting the physical-file cache, independent of the body font cache.
        if(!annotationFonts.TryGetValue(path,out var font))
        {
            if(annotationFonts.Count>=8||annotationFontBytes>=32*1024*1024)throw new InvalidDataException("Reader annotation font count/byte budget exceeded.");
            var data=ReadPart(path,Math.Min(16*1024*1024,32*1024*1024-annotationFontBytes));annotationFontBytes+=data.Length;font=SfntFont.Load(data);
            if(!font.CanEmbedOutlines||(font.EmbeddingFlags!.Value&0x0100)!=0)throw new NotSupportedException("Text annotation font must permit outline embedding and subsetting.");annotationFonts.Add(path,font);
        }
        var runes=definition.Text.EnumerateRunes().ToArray();var measured=new List<double>(Math.Max(0,runes.Length-1));var matrix=definition.LocalTransform;var cursor=definition.X;var scale=definition.Size/font.UnitsPerEm;
        void Point(double x,double y)
        {
            TextWork(1);var p=matrix.Transform(new(x,y));if(!double.IsFinite(p.X)||!double.IsFinite(p.Y)||p.X<0||p.Y<0||p.X>definition.Boundary.Width||p.Y>definition.Boundary.Height)throw new NotSupportedException("Text annotation ink or advance exceeds its appearance; automatic shrink/reflow is unsupported.");
        }
        Point(cursor,definition.Y);
        for(var index=0;index<runes.Length;index++)
        {
            TextWork(1);var glyph=font.GetGlyphId(runes[index].Value);if(glyph==0)throw new NotSupportedException($"Text annotation font has no glyph for U+{runes[index].Value:X}.");
            if(!annotationOutlines.TryGetValue((path,glyph),out var outline))
            {
                if(annotationOutlines.Count>=4096)throw new InvalidDataException("Reader annotation unique glyph budget exceeded.");outline=font.GetOutline(glyph);TextWork((long)outline.DecodingWork+outline.Commands.Count);
                if(outline.Commands.Count>200000-annotationOutlineCommands)throw new InvalidDataException("Reader annotation cached outline budget exceeded.");annotationOutlineCommands+=outline.Commands.Count;annotationOutlines.Add((path,glyph),outline);
            }
            foreach(var command in outline.Commands)for(var c=0;c<command.Values.Count;c+=2)Point(cursor+command.Values[c]*scale,definition.Y-command.Values[c+1]*scale);
            var advance=font.GetGlyphMetrics(glyph).AdvanceWidth*scale;
            if(index+1<runes.Length){var step=explicitSteps?[index]??advance;if(!double.IsFinite(step)||step<0||step>5000)throw new NotSupportedException("Text annotation gap is outside supported bounds.");measured.Add(step);cursor+=step;Point(cursor,definition.Y);}
            else Point(cursor+advance,definition.Y);
        }
        return Array.AsReadOnly(measured.ToArray());
    }
}
