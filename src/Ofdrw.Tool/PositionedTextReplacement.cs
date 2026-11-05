using System.Buffers;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;

namespace Ofdrw.Tool;

internal sealed partial record TextReplacement
{
    internal static (XElement Xml,XElement[] Codes,OfdId Font) PositionedSource(GraphicObject graphic,int count,int maxCodes,Action<int> charge)
    {
        if(graphic.Kind!="TextObject")throw new NotSupportedException("Position-preserving replacement requires a direct host TextObject.");
        var cost=graphic.SnapshotCost;charge(checked(cost.Nodes+(int)cost.Characters));var xml=graphic.ToXml();
        var attrs="ID Boundary CTM DrawParam LineWidth Alpha Visible Font Size HScale CharDirection ReadDirection Stroke Fill".Split(' ');
        if(xml.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!attrs.Contains(a.Name.LocalName)))||xml.Elements().Any(e=>e.Name!=OfdXml.Namespace+"TextCode"&&e.Name!=OfdXml.Namespace+"FillColor"&&e.Name!=OfdXml.Namespace+"StrokeColor"))
            throw new NotSupportedException("Position-preserving replacement refuses clips, glyph maps, actions and unported text properties.");
        if(xml.Attribute("Stroke")is{}stroke&&XmlConvert.ToBoolean(stroke.Value)||xml.Attribute("Fill")is{}fill&&!XmlConvert.ToBoolean(fill.Value))throw new NotSupportedException("Position-preserving replacement requires filled unstroked text.");
        _=TextOrientation.Parse((string?)xml.Attribute("CharDirection"));_=TextOrientation.ParseReading((string?)xml.Attribute("ReadDirection"));
        var codes=xml.Elements(OfdXml.Namespace+"TextCode").Take(maxCodes+1).ToArray();
        if(codes.Length<1||codes.Length>maxCodes)throw new InvalidDataException("Positioned TextCode count limit exceeded.");
        if(codes.Length!=count)throw new ArgumentException("Supply exactly one replacement for every source TextCode.");
        if(codes[0].Attribute("X")==null||codes[0].Attribute("Y")==null||codes.Any(c=>c.HasElements||c.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||a.Name.LocalName is not("X"or"Y"or"DeltaX"or"DeltaY")))))
            throw new NotSupportedException("Positioned source requires first explicit X/Y and only bounded X/Y/DeltaX/DeltaY code attributes.");
        return(xml,codes,OfdId.Parse(xml.RequireAttribute("Font")));
    }
    internal static TextReplacement KeepPositions(GraphicObject graphic,XElement xml,XElement[] codes,IReadOnlyList<string> texts,SfntFont font,Action<int> charge,Func<ushort,GlyphOutline> decodeOutline)
    {
        var size=OfdXml.ParseNumber(xml.RequireAttribute("Size"));var horizontal=xml.Attribute("HScale")is{}hs?OfdXml.ParseNumber(hs.Value):1;
        if(size<=0||size>1000||horizontal<1e-6||horizontal>100||!font.CanEmbedOutlines)throw new NotSupportedException("Positioned replacement requires bounded size/HScale and an embeddable outline font.");
        var direction=TextOrientation.Parse((string?)xml.Attribute("CharDirection"));var matrix=graphic.Style.Transform??AffineMatrix.Identity;var determinant=matrix.A*matrix.D-matrix.B*matrix.C;
        if(!double.IsFinite(determinant)||Math.Abs(determinant)<1e-12||new[]{matrix.A,matrix.B,matrix.C,matrix.D}.Any(v=>Math.Abs(v)>1000)||Math.Abs(matrix.E)>1e6||Math.Abs(matrix.F)>1e6)throw new NotSupportedException("Positioned source CTM must be bounded and nonsingular.");
        var boundary=graphic.Boundary??throw new InvalidDataException("Positioned text lacks Boundary.");var worldMatrix=matrix.Then(new(1,0,0,1,boundary.X,boundary.Y));var hull=new List<Point>();var output=new List<MeasuredTextCode>();var outlines=new Dictionary<ushort,GlyphOutline>();double originX=0,originY=0;var any=false;
        void Point(Point point)
        {
            charge(1);if(hull.Count>=200000)throw new InvalidDataException("Positioned replacement hull limit exceeded.");var p=matrix.Transform(point);
            if(!double.IsFinite(p.X)||!double.IsFinite(p.Y)||p.X<0||p.Y<0||p.X>boundary.Width||p.Y>boundary.Height)throw new NotSupportedException("Positioned replacement ink/baseline overflows the original Boundary.");
            p=worldMatrix.Transform(point);if(!double.IsFinite(p.X)||!double.IsFinite(p.Y)||Math.Abs(p.X)>1e9||Math.Abs(p.Y)>1e9||p.X<boundary.X||p.Y<boundary.Y||p.X>boundary.X+boundary.Width||p.Y>boundary.Y+boundary.Height)throw new NotSupportedException("Positioned replacement world coordinate exceeds bounds.");hull.Add(p);
        }
        List<Rune> Runes(string text,bool replacement)
        {
            var result=new List<Rune>();var remaining=text.AsSpan();
            while(!remaining.IsEmpty)
            {
                charge(1);if(result.Count>=16384)throw new InvalidDataException("Positioned source scalar limit exceeded.");
                if(Rune.DecodeFromUtf16(remaining,out var rune,out var consumed)!=OperationStatus.Done)throw new ArgumentException("Positioned replacement contains invalid UTF16.");remaining=remaining[consumed..];var cp=rune.Value;
                if(replacement&&(!(cp is >=0x20 and <=0x24f or >=0x3000 and <=0x303f or >=0x3400 and <=0x9fff or >=0xff01 and <=0xff60 or >=0xffe0 and <=0xffe6 or >=0x20000 and <=0x323af)||Rune.GetUnicodeCategory(rune)is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format or UnicodeCategory.Control))
                    throw new NotSupportedException("Positioned replacement supports plain printable Latin/Han, without shaping, marks or BiDi.");
                result.Add(rune);
            }
            return result;
        }
        double Number(string raw){var value=OfdXml.ParseNumber(raw);if(Math.Abs(value)>1e9)throw new NotSupportedException("Positioned baseline/delta exceeds bounds.");return value;}
        double[] Deltas(string? raw,int count)
        {
            if(raw?.Length>65536)throw new InvalidDataException("Positioned delta source length exceeded.");var values=new List<double>();
            if(!string.IsNullOrWhiteSpace(raw))
            {
                var tokens=raw.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);charge(tokens.Length);
                for(var i=0;i<tokens.Length;i++)
                {
                    var repeat=1;if(tokens[i]=="g"){if(i+2>=tokens.Length||!int.TryParse(tokens[++i],NumberStyles.Integer,CultureInfo.InvariantCulture,out repeat)||repeat<1)throw new FormatException("Invalid positioned delta repetition.");i++;}
                    if(repeat>16384-values.Count)throw new InvalidDataException("Positioned delta expansion limit exceeded before allocation.");var value=Number(tokens[i]);charge(repeat);for(var j=0;j<repeat;j++)values.Add(value);
                }
            }
            while(values.Count<Math.Max(0,count-1)){charge(1);values.Add(values.Count==0?0:values[^1]);}return values.ToArray();
        }
        for(var ci=0;ci<codes.Length;ci++)
        {
            var code=codes[ci];var before=Runes(code.Value,false);var after=Runes(texts[ci],true);if(before.Count!=after.Count)throw new ArgumentException("Position-preserving replacement requires equal Unicode scalar counts in every TextCode.");
            if(code.Attribute("X")is{}x)originX=Number(x.Value);if(code.Attribute("Y")is{}y)originY=Number(y.Value);
            var dx=Deltas((string?)code.Attribute("DeltaX"),after.Count);var dy=Deltas((string?)code.Attribute("DeltaY"),after.Count);var baseline=new Point(originX,originY);Point(baseline);
            for(var i=0;i<after.Count;i++)
            {
                var id=font.GetGlyphId(after[i].Value);if(id==0)throw new NotSupportedException($"Positioned replacement font lacks U+{after[i].Value:X}.");
                if(!outlines.TryGetValue(id,out var outline)){outline=decodeOutline(id);outlines.Add(id,outline);}
                var scale=size/font.UnitsPerEm;var glyphMatrix=TextOrientation.GlyphMatrix(direction,scale,horizontal,baseline);
                foreach(var command in outline.Commands)for(var j=0;j<command.Values.Count;j+=2)
                {
                    // Preserve the native/automatic editor binary64 evaluation order.
                    // Premultiplying scale*HScale can move a boundary witness by1ULP.
                    if(direction==0)Point(new(baseline.X+command.Values[j]*scale*horizontal,baseline.Y-command.Values[j+1]*scale));
                    else Point(glyphMatrix.Transform(new(command.Values[j],command.Values[j+1])));
                }
                any=true;if(i+1<after.Count){baseline=new(baseline.X+dx[i],baseline.Y+dy[i]);Point(baseline);}
            }
            output.Add(new(texts[ci],null,null,null){KeepPositions=true});
        }
        if(!any)_=decodeOutline(0);
        return new(output.AsReadOnly(),hull.AsReadOnly());
    }
}

public sealed partial class OfdEditor
{
    /// <summary>Replace every direct host TextCode with equal scalar count, retaining its exact
    /// X/Y/DeltaX/DeltaY declarations. Explicit positions are never rotated or remeasured.
    /// Plain filled Latin/Han only; bounded ink must fit the original/current viewport.
    /// Content commits atomically; attempted work/font reservations persist on failure.</summary>
    public OfdEditor ReplaceTextCodesKeepingPositions(int number,OfdId objectId,IReadOnlyList<string> texts)
    {
        ArgumentNullException.ThrowIfNull(texts);if(texts.Count<1||texts.Count>limits.MaxTextCodes)throw new InvalidDataException("Positioned replacement code count exceeds budget.");
        var snapshot=new string[texts.Count];long characters=0;for(var i=0;i<snapshot.Length;i++){snapshot[i]=texts[i]??throw new ArgumentException("Replacement code is null.");characters+=snapshot[i].Length;if(characters>limits.MaxTextCharacters)throw new InvalidDataException("Positioned replacement character budget exceeded.");}
        var selected=SelectObject(number,objectId);var composition=Composition(selected.Page);if(composition.Pieces.Count!=1)throw new NotSupportedException("Positioned replacement on mixed pieces requires Build/reopen first.");
        Charge(selected.Count+1);
        if(composition.Pieces[0].TextReplacements?.ContainsKey(selected.Ordinal)==true)
            throw new NotSupportedException("Build and reopen before position-preserving replacement after another text edit on this object.");
        void Consume(int n){if(n<0||n>limits.MaxOperationWork-work){work=limits.MaxOperationWork;throw new InvalidDataException("Positioned replacement work limit exceeded.");}work+=n;}
        var input=TextReplacement.PositionedSource(selected.Object,snapshot.Length,limits.MaxTextCodes,Consume);var font=selected.Page.Reader.GetPageResources(selected.Page.Number,selected.Page.Document).ResolveEmbeddedFont(input.Font).Font;
        if(!replacementFonts.Contains(font))
        {if(replacementFonts.Count>=limits.MaxFonts||font.DataLength>limits.MaxFontBytes-replacementFontBytes)throw new InvalidDataException("Positioned replacement font cache limit exceeded.");replacementFonts.Add(font);replacementFontBytes+=font.DataLength;}
        GlyphOutline Outline(ushort id)
        {
            var allowance=limits.MaxOperationWork-work;if(allowance<=0)throw new InvalidDataException("Positioned replacement outline work budget exhausted.");work+=allowance;
            var value=font.GetOutline(id);var used=checked(value.DecodingWork+value.Commands.Count);if(used>allowance)throw new InvalidDataException("Positioned replacement outline work budget exceeded.");work-=allowance-used;return value;
        }
        var replacement=TextReplacement.KeepPositions(selected.Object,input.Xml,input.Codes,snapshot,font,Consume,Outline);var result=composition.ReplaceText(selected.Ordinal,replacement);
        Consume(checked((int)(result.TextValidationWork+result.AnnotationValidationWork)));result.ValidateAnnotations(merge);result.ValidateTextFits();result.ValidateLinks();pages[selected.Index]=selected.Page with{Composition=result,Crop=null};return this;
    }
}
