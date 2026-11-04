using System.Buffers.Binary;

namespace Ofdrw.Font;

public sealed partial class SfntFont
{
    // Deferred to outline use so metadata/metrics keep their old contract.
    // Lazy retains both validated IDs and validation failures, not raw table clones.
    private readonly Lazy<ushort[]> colourBaseGlyphs;
    private ushort[] ReadColourBaseGlyphs()
    {
        var colr=tables.TryGetValue("COLR",out var c);var cpal=tables.TryGetValue("CPAL",out var p);
        return ValidateColourMetadata(bytes,colr?(c.Offset,c.Length):null,cpal?(p.Offset,p.Length):null,GlyphCount,true);
    }
    // Reused by collection extraction before copying: offsets are absolute in
    // the input file, and each face supplies its own maxp glyph count. The
    // validation-only mode never allocates a base-GID array or clones SFNT data.
    internal static ushort[] ValidateColourMetadata(ReadOnlySpan<byte> data,(int Offset,int Length)? colr,(int Offset,int Length)? cpal,int glyphCount,bool collectBaseIds,Action<long>? charge=null)
    {
        if(colr==null&&cpal==null)return [];
        charge?.Invoke(26);
        if(colr==null||cpal==null)throw new NotSupportedException("Plain outlines require a paired supported COLR0/CPAL0 declaration.");
        var c=colr.Value;var p=cpal.Value;ColourRange(c.Offset,c.Length,data.Length);ColourRange(p.Offset,p.Length,data.Length);
        ColourRange(0,14,c.Length);ColourRange(0,12,p.Length);
        if(glyphCount<1||glyphCount>ushort.MaxValue)throw new InvalidDataException("Color metadata requires a positive bounded glyph count.");
        if(ColourWord(data,c.Offset)!=0||ColourWord(data,p.Offset)!=0)throw new NotSupportedException("Only bounded COLR0/CPAL0 metadata can accompany ordinary monochrome outlines.");
        var bases=ColourWord(data,c.Offset+2);var layers=ColourWord(data,c.Offset+12);var entries=ColourWord(data,p.Offset+2);var palettes=ColourWord(data,p.Offset+4);var records=ColourWord(data,p.Offset+6);
        if(bases==0||layers==0||entries==0||palettes==0||records==0)throw new NotSupportedException("Empty color metadata is outside the supported paired subset.");
        if(bases>16384||palettes>256||entries>4096)throw new InvalidDataException("Color metadata record budget exceeded.");
        int Offset(uint value,int header,int size,int length)
        {if(value>int.MaxValue||value<header)throw new InvalidDataException("Color metadata offset overlaps header or exceeds integer range.");var at=(int)value;ColourRange(at,size,length);return at;}
        var baseAt=Offset(ColourLong(data,c.Offset+4),14,bases*6,c.Length);var layerAt=Offset(ColourLong(data,c.Offset+8),14,layers*4,c.Length);
        if(baseAt<layerAt+layers*4&&layerAt<baseAt+bases*6)throw new InvalidDataException("Color metadata base/layer arrays overlap.");
        var paletteHeader=12+palettes*2;ColourRange(0,paletteHeader,p.Length);_=Offset(ColourLong(data,p.Offset+8),paletteHeader,records*4,p.Length);
        charge?.Invoke(2L*palettes+6L*bases+4L*layers);
        for(var i=0;i<palettes;i++)if(ColourWord(data,p.Offset+12+i*2)+entries>records)throw new InvalidDataException("CPAL palette exceeds its color records.");
        var result=collectBaseIds?new ushort[bases]:Array.Empty<ushort>();var previous=-1;
        for(var i=0;i<bases;i++)
        {
            var at=c.Offset+baseAt+i*6;var glyph=ColourWord(data,at);var first=ColourWord(data,at+2);var count=ColourWord(data,at+4);
            if(glyph>=glyphCount||glyph<=previous||count==0||first+count>layers)throw new InvalidDataException("Invalid or unsorted COLR base/layer range.");
            if(collectBaseIds)result[i]=glyph;previous=glyph;
        }
        for(var i=0;i<layers;i++)
        {
            var at=c.Offset+layerAt+i*4;var glyph=ColourWord(data,at);var palette=ColourWord(data,at+2);
            if(glyph>=glyphCount||palette!=ushort.MaxValue&&palette>=entries)throw new InvalidDataException("COLR layer glyph or palette index is invalid.");
        }
        return result;
    }
    private static void ColourRange(int offset,int length,int total)
    {if(offset<0||length<0||(long)offset+length>total)throw new InvalidDataException("Truncated color metadata extent.");}
    private static ushort ColourWord(ReadOnlySpan<byte> bytes,int offset)=>BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(offset,2));
    private static uint ColourLong(ReadOnlySpan<byte> bytes,int offset)=>BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(offset,4));
    private void RequireMonochromeGlyph(ushort glyph)
    {
        if(Array.BinarySearch(colourBaseGlyphs.Value,glyph)>=0)throw new NotSupportedException("This glyph has a COLR color presentation; monochrome replacement is unsupported.");
    }
}
