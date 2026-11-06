using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>Detached bounded CGTransform declaration. Positions/counts are UTF16 units.
/// A declaration alone does not establish shaping, font identity or glyph positions.</summary>
public sealed class OfdGlyphTransform
{
    public int CodePosition {get;}
    public int CodeCount {get;}
    public IReadOnlyList<ushort> Glyphs {get;}
    public int GlyphCount=>Glyphs.Count;
    public OfdGlyphTransform(int codePosition,IEnumerable<ushort> glyphs,int codeCount=1)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        if(codePosition<0||codeCount<1||(long)codePosition+codeCount>32768)throw new ArgumentOutOfRangeException(nameof(codePosition));
        var copy=glyphs.Take(257).ToArray();if(copy.Length is<1 or>256)throw new InvalidDataException("Glyph transform requires1..256 explicit glyph IDs.");
        CodePosition=codePosition;CodeCount=codeCount;Glyphs=Array.AsReadOnly(copy);
    }
    public XElement ToXml()=>OfdXml.Element("CGTransform",new XAttribute("CodePosition",CodePosition),new XAttribute("CodeCount",CodeCount),new XAttribute("GlyphCount",GlyphCount),OfdXml.Element("Glyphs",string.Join(' ',Glyphs.Select(g=>g.ToString(CultureInfo.InvariantCulture)))));
    internal static int Integer(XElement e,string name,int? missing=null,Action<long>? charge=null)
    {
        var raw=(string?)e.Attribute(name);if(raw==null)return missing??throw new InvalidDataException("Missing glyph transform "+name);
        charge?.Invoke(raw.Length);
        if(raw.Length>32768||!int.TryParse(raw,NumberStyles.Integer,CultureInfo.InvariantCulture,out var value))throw new InvalidDataException("Invalid glyph transform "+name);
        return value;
    }
    internal static string Text(XElement e,int maximum,Action<long> charge)
    {
        var b=new StringBuilder();var nodes=0;
        foreach(var node in e.Nodes())
        {
            charge(1);if(++nodes>65536)throw new InvalidDataException("Glyph mapping text node budget exceeded.");
            if(node is XText t){if(t.Value.Length>maximum-b.Length)throw new InvalidDataException("Glyph mapping text length budget exceeded before append.");charge(t.Value.Length);b.Append(t.Value);}
            else if(node is not(XComment or XProcessingInstruction))throw new NotSupportedException("Mapped text requires plain text content.");
        }
        return b.ToString();
    }
    internal static void Attributes(XElement e,bool declaration,Action<long> charge)
    {
        var count=0;
        foreach(var a in e.Attributes())
        {
            charge(1);if(++count>64)throw new InvalidDataException("Glyph mapping attribute budget exceeded.");
            if(a.IsNamespaceDeclaration)continue;
            if(a.Name.Namespace!=XNamespace.None||(declaration?a.Name.LocalName is not("CodePosition"or"CodeCount"or"GlyphCount"):a.Name.LocalName is not("X"or"Y"or"DeltaX"or"DeltaY")))throw new NotSupportedException("Unsupported glyph mapping attribute.");
        }
    }
    public static OfdGlyphTransform Parse(XElement e,Action<long>? charge=null)
    {
        ArgumentNullException.ThrowIfNull(e);long work=0;
        void Bill(long n){if(n<0||n>1024*1024-work)throw new InvalidDataException("Glyph declaration work budget exceeded.");charge?.Invoke(n);work+=n;}
        Bill(1);if(e.Name!=OfdXml.Namespace+"CGTransform")throw new NotSupportedException("Expected OFD CGTransform.");
        Attributes(e,true,Bill);
        var count=Integer(e,"GlyphCount",1,Bill);if(count is<1 or>256)throw new InvalidDataException("Glyph transform count exceeds1..256.");
        XElement? child=null;var nodes=0;
        foreach(var node in e.Nodes())
        {
            Bill(1);if(++nodes>65536)throw new InvalidDataException("Glyph declaration node budget exceeded.");
            if(node is XElement c){if(c.Name!=OfdXml.Namespace+"Glyphs")throw new NotSupportedException("Unsupported CGTransform child.");if(child!=null)throw new InvalidDataException("CGTransform requires one Glyphs element.");child=c;}
            else if(node is XText t){Bill(t.Value.Length);if(t.Value.Length>4096||!string.IsNullOrWhiteSpace(t.Value))throw new NotSupportedException("Unexpected CGTransform text.");}
            else if(node is not(XComment or XProcessingInstruction))throw new NotSupportedException("Unsupported CGTransform node.");
        }
        if(child==null)throw new InvalidDataException("CGTransform requires one Glyphs element.");var attributes=0;
        foreach(var a in child.Attributes()){Bill(1);if(++attributes>64)throw new InvalidDataException("Glyph text attribute budget exceeded.");if(!a.IsNamespaceDeclaration)throw new NotSupportedException("Glyphs must contain plain integer text.");}
        // Preserve the former RequiredText.Trim boundary behavior, including NBSP.
        var tokens=Text(child,4096,Bill).Trim().Split([' ','\t','\r','\n'],StringSplitOptions.RemoveEmptyEntries);
        if(tokens.Length!=count)throw new InvalidDataException("GlyphCount does not match explicit Glyphs.");
        var glyphs=new ushort[count];for(var i=0;i<count;i++){Bill(1);if(!ushort.TryParse(tokens[i],NumberStyles.Integer,CultureInfo.InvariantCulture,out glyphs[i]))throw new InvalidDataException("Invalid glyph ID.");}
        return new(Integer(e,"CodePosition",charge:Bill),glyphs,Integer(e,"CodeCount",1,Bill));
    }
}

public sealed record GlyphSubstitution(int Length,ushort Glyph)
{
    public IReadOnlyList<ushort>? Expansion {get;init;}
    public IReadOnlyList<Point>? ExpansionOffsets {get;init;}
    /// <summary>Validate explicit nominal-metric horizontal placement; no guessed gaps or offsets.</summary>
    public double ExpansionAdvance(Func<ushort,double> advance,Action<long>? charge=null)
    {
        if(Expansion==null||ExpansionOffsets==null||Expansion.Count!=ExpansionOffsets.Count)throw new InvalidOperationException("No explicit cluster expansion.");
        var x=0d;for(var i=0;i<Expansion.Count;i++){charge?.Invoke(1);if(ExpansionOffsets[i]!=new Point(x,0))throw new NotSupportedException("Expanded scalar requires exact nominal-metric DeltaX and zero DeltaY.");var step=advance(Expansion[i]);if(!double.IsFinite(step)||step<0)throw new NotSupportedException("Expanded scalar requires nonnegative nominal advances.");x+=step;if(!double.IsFinite(x)||x>1e9)throw new InvalidDataException("Expanded scalar advance exceeds coordinate budget.");}
        if(x<=0)throw new NotSupportedException("Expanded scalar requires positive total advance.");return x;
    }
}

/// <summary>Rendering-only bounded plan. Keeps raw wire declarations unchanged. Existing
/// one-glyph clusters and BMP one-to-one batches retain their original contract.
/// A whole single-scalar or unequal-count code of at most256UTF16 units may expand with literal output gaps; consumers
/// must validate nominal placement via ExpansionAdvance before drawing.</summary>
public static class TextGlyphMappings
{
    public static IReadOnlyDictionary<int,GlyphSubstitution> Read(XElement owner,int fontGlyphCount,Action<long>? charge=null)
    {
        ArgumentNullException.ThrowIfNull(owner);if(fontGlyphCount is<1 or>65535)throw new ArgumentOutOfRangeException(nameof(fontGlyphCount));
        // Retain the existing16384glyph legacy floor (AddShapedText can emit one
        // declaration/TextCode per glyph). Only new batch objects use the1024 cap.
        long work=0;void Bill(long n){if(n<0||n>1024*1024-work)throw new InvalidDataException("Text glyph mapping work budget exceeded.");charge?.Invoke(n);work+=n;}
        var raw=new List<XElement>();var codes=new List<XElement>();
        foreach(var node in owner.Nodes())
        {
            Bill(1);if(node is not XElement e)continue;
            if(e.Name==OfdXml.Namespace+"CGTransform"){if(raw.Count>=16384)throw new InvalidDataException("Text glyph declaration budget exceeded.");OfdGlyphTransform.Attributes(e,true,Bill);raw.Add(e);}
            else if(e.Name==OfdXml.Namespace+"TextCode"){if(codes.Count>=16384)throw new InvalidDataException("Mapped TextCode count budget exceeded.");OfdGlyphTransform.Attributes(e,false,Bill);codes.Add(e);}
        }
        var result=new Dictionary<int,GlyphSubstitution>();if(raw.Count==0)return new ReadOnlyDictionary<int,GlyphSubstitution>(result);
        long declared=0;var batch=false;
        foreach(var e in raw){Bill(1);var n=OfdGlyphTransform.Integer(e,"GlyphCount",1,Bill);if(n is<1 or>256||n>16384-declared)throw new InvalidDataException("Text mapped glyph admission exceeds16384.");declared+=n;batch|=n>1;}
        if(batch&&(raw.Count>1024||codes.Count>1024))throw new InvalidDataException("Batch text declarations/TextCode count exceed1024.");
        var all=new StringBuilder();var spans=new List<(int Start,int End,XElement Code,string Text)>();
        foreach(var code in codes)
        {
            Bill(1);var value=OfdGlyphTransform.Text(code,32768-all.Length,Bill);spans.Add((all.Length,all.Length+value.Length,code,value));all.Append(value);
        }
        var text=all.ToString();var boundaries=new bool[text.Length+1];boundaries[0]=true;
        // A source cluster belongs to one TextCode. Index ownership once rather
        // than repeatedly scanning up to16384 code spans for every declaration.
        var owners=new int[text.Length];
        for(var codeIndex=0;codeIndex<spans.Count;codeIndex++)
        {
            var s=spans[codeIndex];Bill(1);
            for(var at=s.Start;at<s.End;)
            {
                Bill(1);owners[at]=codeIndex;var c=text[at++];
                if(char.IsHighSurrogate(c)){if(at>=s.End||!char.IsLowSurrogate(text[at]))throw new InvalidDataException("Invalid UTF16 within mapped TextCode.");Bill(1);owners[at++]=codeIndex;}
                else if(char.IsLowSurrogate(c))throw new InvalidDataException("Invalid UTF16 within mapped TextCode.");boundaries[at]=true;
            }
        }
        var transforms=raw.Select(e=>OfdGlyphTransform.Parse(e,Bill)).ToArray();
        if(batch&&text.IndexOfAny(['\r','\n'])>=0)throw new NotSupportedException("Batch glyph maps require no CR/LF.");
        static bool Scalar(string value)=>value.Length==1||value.Length==2&&char.IsHighSurrogate(value[0])&&char.IsLowSurrogate(value[1]);
        static bool Expandable(OfdGlyphTransform t,string value)=>Scalar(value)||value.Length<=256&&t.CodeCount!=t.GlyphCount;
        var hasExpansion=false;
        if(batch)foreach(var t in transforms){Bill(1);if(t.CodePosition>=owners.Length||t.CodePosition+t.CodeCount>text.Length)continue;var span=spans[owners[t.CodePosition]];if(t.GlyphCount>1&&t.CodePosition==span.Start&&t.CodePosition+t.CodeCount==span.End&&Expandable(t,span.Text))hasExpansion=true;}
        var occupied=new bool[text.Length];var checkedCodes=new HashSet<XElement>();
        foreach(var t in transforms)
        {
            Bill(1);var end=t.CodePosition+t.CodeCount;
            if(end>text.Length||!boundaries[t.CodePosition]||!boundaries[end])throw new InvalidDataException("CGTransform range splits/outside Unicode scalar.");
            var ownerSpan=spans[owners[t.CodePosition]];
            if(end>ownerSpan.End)throw new NotSupportedException("A glyph cluster must stay within one TextCode.");
            foreach(var glyph in t.Glyphs){Bill(1);if(glyph>=fontGlyphCount)throw new InvalidDataException("CGTransform glyph exceeds font glyph count.");}
            for(var at=t.CodePosition;at<end;at++){Bill(1);if(occupied[at])throw new InvalidDataException("Duplicate/overlapping CGTransform ranges.");occupied[at]=true;}
            if(t.GlyphCount>1&&t.CodePosition==ownerSpan.Start&&end==ownerSpan.End&&Expandable(t,ownerSpan.Text))
            {
                if(ownerSpan.Code.Attribute("X")==null||ownerSpan.Code.Attribute("Y")==null)throw new NotSupportedException("Expanded scalar requires explicit X/Y.");
                foreach(var axis in new[]{"X","Y"})if(Math.Abs(OfdXml.ParseNumber(ownerSpan.Code.RequireAttribute(axis)))>1e9)throw new InvalidDataException("Expanded scalar origin exceeds budget.");
                double[] Steps(string name,bool required)
                {
                    var raw=(string?)ownerSpan.Code.Attribute(name);if(raw==null){if(required)throw new NotSupportedException("Expanded scalar requires explicit DeltaX.");return new double[t.GlyphCount-1];}
                    Bill(raw.Length);var tokens=raw.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);if(tokens.Length!=t.GlyphCount-1)throw new NotSupportedException("Expanded scalar requires one literal delta per output glyph gap.");
                    var values=new double[tokens.Length];for(var i=0;i<tokens.Length;i++){Bill(1);values[i]=OfdXml.ParseNumber(tokens[i]);if(Math.Abs(values[i])>1e9)throw new InvalidDataException("Expanded scalar delta exceeds budget.");}return values;
                }
                var dx=Steps("DeltaX",true);var dy=Steps("DeltaY",false);var points=new Point[t.GlyphCount];double x=0,y=0;
                for(var i=0;i<points.Length;i++){Bill(1);points[i]=new(x,y);if(i<dx.Length){x+=dx[i];y+=dy[i];if(!double.IsFinite(x)||!double.IsFinite(y)||Math.Abs(x)>1e9||Math.Abs(y)>1e9)throw new InvalidDataException("Expanded scalar prefix exceeds budget.");}}
                result.Add(t.CodePosition,new(t.CodeCount,t.Glyphs[0]){Expansion=Array.AsReadOnly(t.Glyphs.ToArray()),ExpansionOffsets=Array.AsReadOnly(points)});continue;
            }
            if(batch&&t.GlyphCount==1&&t.CodeCount!=1&&!hasExpansion)throw new NotSupportedException("Legacy batch mappings cannot mix count-changing clusters.");
            if(t.GlyphCount>1&&t.CodeCount!=t.GlyphCount)throw new NotSupportedException("Count-changing mappings require a bounded whole TextCode with explicit placement.");
            if(t.GlyphCount>1)
            {
                var s=ownerSpan;
                if(checkedCodes.Add(s.Code))
                {
                    var delta=(string?)s.Code.Attribute("DeltaX");Bill(s.Text.Length+(long)(delta?.Length??0));if(s.Text.Any(char.IsSurrogate)||string.IsNullOrWhiteSpace(delta))throw new NotSupportedException("Batch TextCode requires BMP characters and explicit DeltaX.");
                }
                for(var n=0;n<t.GlyphCount;n++){Bill(1);result.Add(t.CodePosition+n,new(1,t.Glyphs[n]));}
            }
            else result.Add(t.CodePosition,new(t.CodeCount,t.Glyphs[0]));
        }
        return new ReadOnlyDictionary<int,GlyphSubstitution>(result);
    }
}
