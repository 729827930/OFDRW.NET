namespace Ofdrw.Font;

public sealed partial class SfntFont
{
    // Deferred to outline use so metadata/metrics keep their old contract.
    // Lazy retains both validated IDs and validation failures, not raw table clones.
    private readonly Lazy<ushort[]> colourBaseGlyphs;
    private ushort[] ReadColourBaseGlyphs()
    {
        var colr=tables.TryGetValue("COLR",out var c);var cpal=tables.TryGetValue("CPAL",out var p);
        if(!colr&&!cpal)return [];
        if(!colr||!cpal)throw new NotSupportedException("Plain outlines require a paired supported COLR0/CPAL0 declaration.");
        Range(0,14,c.Length);Range(0,12,p.Length);
        if(U16(c.Offset)!=0||U16(p.Offset)!=0)throw new NotSupportedException("Only bounded COLR0/CPAL0 metadata can accompany ordinary monochrome outlines.");
        var bases=U16(c.Offset+2);var layers=U16(c.Offset+12);var entries=U16(p.Offset+2);var palettes=U16(p.Offset+4);var records=U16(p.Offset+6);
        if(bases==0||layers==0||entries==0||palettes==0||records==0)throw new NotSupportedException("Empty color metadata is outside the supported paired subset.");
        if(bases>16384||palettes>256||entries>4096)throw new InvalidDataException("Color metadata record budget exceeded.");
        int Offset(uint value,int header,int size,int length)
        {if(value>int.MaxValue||value<header)throw new InvalidDataException("Color metadata offset overlaps header or exceeds integer range.");var at=(int)value;Range(at,size,length);return at;}
        var baseAt=Offset(U32(c.Offset+4),14,bases*6,c.Length);var layerAt=Offset(U32(c.Offset+8),14,layers*4,c.Length);
        if(baseAt<layerAt+layers*4&&layerAt<baseAt+bases*6)throw new InvalidDataException("Color metadata base/layer arrays overlap.");
        var paletteHeader=12+palettes*2;Range(0,paletteHeader,p.Length);_=Offset(U32(p.Offset+8),paletteHeader,records*4,p.Length);
        for(var i=0;i<palettes;i++)if(U16(p.Offset+12+i*2)+entries>records)throw new InvalidDataException("CPAL palette exceeds its color records.");
        var result=new ushort[bases];var previous=-1;
        for(var i=0;i<bases;i++)
        {
            var at=c.Offset+baseAt+i*6;var glyph=U16(at);var first=U16(at+2);var count=U16(at+4);
            if(glyph>=GlyphCount||glyph<=previous||count==0||first+count>layers)throw new InvalidDataException("Invalid or unsorted COLR base/layer range.");
            result[i]=glyph;previous=glyph;
        }
        for(var i=0;i<layers;i++)
        {
            var at=c.Offset+layerAt+i*4;var glyph=U16(at);var palette=U16(at+2);
            if(glyph>=GlyphCount||palette!=ushort.MaxValue&&palette>=entries)throw new InvalidDataException("COLR layer glyph or palette index is invalid.");
        }
        return result;
    }
    private void RequireMonochromeGlyph(ushort glyph)
    {
        if(Array.BinarySearch(colourBaseGlyphs.Value,glyph)>=0)throw new NotSupportedException("This glyph has a COLR color presentation; monochrome replacement is unsupported.");
    }
}
