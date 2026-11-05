using System.Text;
using Ofdrw.Core;

namespace Ofdrw.Layout;

public sealed partial class FlowDocument
{
    private sealed record VariationParagraph(string Text,ParagraphStyle Style):Block;
    private sealed record VariationLine(IReadOnlyList<OfdGlyphTransform> Maps,IReadOnlyList<double> Deltas);
    private static bool VariationSelector(int value)=>value is >=0x180b and <=0x180d or 0x180f or >=0xfe00 and <=0xfe0f or >=0xe0100 and <=0xe01ef;

    /// <summary>Plain Latin/Han paragraph with declared Unicode variation sequences.
    /// A base plus selector is one indivisible measured glyph; original normalized UTF16 text
    /// is retained. Existing wrapping/alignment/pagination applies. No GSUB/GPOS/legacy kerning,
    /// complex shaping, fallback or rich/table mode. At most1024 variation mappings per line.</summary>
    public FlowDocument AddVariationParagraph(string text,ParagraphStyle style)
    {
        Style(style);ArgumentNullException.ThrowIfNull(text);
        if(blocks.Count>=limits.MaxBlocks||text.Length>2L*limits.MaxScalars-textUnits)throw new InvalidDataException("Flow variation block/text budget exceeded.");
        var normalized=text.Replace("\r\n","\n",StringComparison.Ordinal).Replace('\r','\n');
        Add(new VariationParagraph(normalized,style));textUnits+=text.Length;return this;
    }

    private sealed partial class Engine
    {
        private readonly HashSet<int> variationFonts=[];
        private void ChargeVariationLookup(int font)
        {
            // Flow owns default-limited SfntFont instances. Precharge a conservative
            // whole parser allowance once per font, even if its lazy table is cached:
            // at most1024 encoding rows and65536 aggregate variation records.
            // Shared payload offsets receive no repeated-parse cache credit.
            if(!variationFonts.Contains(font)){Charge(1024*8L+65536*16L);variationFonts.Add(font);}
            Charge(128);
        }
        private VariationLine? PrepareVariationLine(Line line,List<Glyph> glyphs,int start,int end)
        {
            var maps=new List<OfdGlyphTransform>();
            for(var i=start;i<end;i++)
            {
                Charge(1);
                if(glyphs[i].VariationGlyph is not{}id)continue;
                if(maps.Count==1024)throw new InvalidDataException("Flow line exceeds1024 variation mappings.");
                maps.Add(new(glyphs[i].Start-line.Start,[id],glyphs[i].Length));
            }
            if(maps.Count==0)return null;
            Charge(line.Text.Length);var scalars=line.Text.EnumerateRunes().Count();
            if(scalars>16384)throw new InvalidDataException("Flow variation line exceeds downstream scalar admission.");
            // OFD DeltaX addresses the OUTPUT glyph sequence after CGTransform.
            // The writer requires one slot per source-scalar gap; only the output
            // prefix is used, and surplus source slots are explicit zeros.
            var deltas=new double[Math.Max(0,scalars-1)];
            for(var i=start;i+1<end;i++){Charge(1);deltas[i-start]=glyphs[i].Advance;}
            return new(maps.AsReadOnly(),Array.AsReadOnly(deltas));
        }
    }
}
