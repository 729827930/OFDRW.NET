using System.Buffers;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;

namespace Ofdrw.Tool;

internal sealed record MeasuredTextCode(string Text,double? X,double? Y,string? DeltaX,bool Replace=true)
{
    internal bool KeepPositions {get;init;}
    internal string? DeltaY {get;init;}
    internal XElement ToXml()=>OfdXml.Element("TextCode",X is{}x?new XAttribute("X",OfdXml.Number(x)):null,Y is{}y?new XAttribute("Y",OfdXml.Number(y)):null,DeltaX==null?null:new XAttribute("DeltaX",DeltaX),DeltaY==null?null:new XAttribute("DeltaY",DeltaY),Text);
}
internal sealed partial record TextReplacement(IReadOnlyList<MeasuredTextCode> Codes,IReadOnlyList<Point> SourceHull)
{
    internal static OfdId ValidateSource(GraphicObject graphic,bool multiple,int maxCodes,int expectedCount)
    {
        if(graphic.Name!=OfdXml.Namespace+"TextObject")throw new NotSupportedException("Text replacement requires an original direct host TextObject.");
        var xml=graphic.ToXml();var attrs="ID Boundary CTM DrawParam LineWidth Alpha Visible Font Size HScale CharDirection ReadDirection Stroke Fill".Split(' ');
        if(xml.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!attrs.Contains(a.Name.LocalName)))||xml.Elements().Any(e=>e.Name!=OfdXml.Namespace+"TextCode"&&e.Name!=OfdXml.Namespace+"FillColor"&&e.Name!=OfdXml.Namespace+"StrokeColor"))throw new NotSupportedException("Text replacement rejects clips, explicit glyph mappings or unported text properties.");
        if(xml.Attribute("Stroke")is{}stroke&&XmlConvert.ToBoolean(stroke.Value)||xml.Attribute("Fill")is{}fill&&!XmlConvert.ToBoolean(fill.Value))throw new NotSupportedException("Text replacement requires filled, unstroked text.");
        if(TextOrientation.ParseReading((string?)xml.Attribute("ReadDirection"))!=0)throw new NotSupportedException("Automatic text replacement with nonzero ReadDirection is unsupported; rebuild explicit positioned TextCodes instead.");
        var codes=xml.Elements(OfdXml.Namespace+"TextCode").Take(maxCodes+1).ToArray();
        if(codes.Length>maxCodes)throw new InvalidDataException("Source TextCode count limit exceeded.");
        if(codes.Length==0||!multiple&&codes.Length!=1||codes[0].Attribute("X")==null||codes[0].Attribute("Y")==null||codes.Any(c=>c.HasElements||c.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||a.Name.LocalName is not("X"or"Y"or"DeltaX")))))throw new NotSupportedException("Replacement requires supported TextCodes, first explicit X/Y and no DeltaY; ReplaceText accepts one code only.");
        if(codes.Length!=expectedCount)throw new ArgumentException("Replacement contents must match the original TextCode count exactly.");
        return OfdId.Parse(xml.RequireAttribute("Font"));
    }
    internal static (TextReplacement Replacement,int Work) Measure(GraphicObject graphic,IReadOnlyList<string> texts,SfntFont font,int maxWork,IReadOnlySet<int>? selectedCodes=null)
    {
        var xml=graphic.ToXml();var codes=xml.Elements(OfdXml.Namespace+"TextCode").ToArray();var measured=new List<MeasuredTextCode>(codes.Length);var size=OfdXml.ParseNumber(xml.RequireAttribute("Size"));var horizontal=xml.Attribute("HScale")is{}hs?OfdXml.ParseNumber(hs.Value):1;
        if(size<=0||size>1000||horizontal<1e-6||horizontal>100||!font.CanEmbedOutlines)throw new NotSupportedException("Replacement requires bounded text size/HScale and an embeddable outline font.");
        var direction=TextOrientation.Parse((string?)xml.Attribute("CharDirection"));_=TextOrientation.ParseReading((string?)xml.Attribute("ReadDirection"));
        var matrix=graphic.Style.Transform??AffineMatrix.Identity;var determinant=matrix.A*matrix.D-matrix.B*matrix.C;
        if(!double.IsFinite(determinant)||Math.Abs(determinant)<1e-12||new[]{matrix.A,matrix.B,matrix.C,matrix.D}.Any(v=>Math.Abs(v)>1000)||Math.Abs(matrix.E)>1e6||Math.Abs(matrix.F)>1e6)throw new NotSupportedException("Replacement source text CTM must be bounded and nonsingular.");
        var boundary=graphic.Boundary??throw new InvalidDataException("Replacement source lacks Boundary.");var hull=new List<Point>();var outlines=new Dictionary<ushort,GlyphOutline>();var work=0;double anchorX=0,anchorY=0;var anyGlyph=false;
        void Charge(int units){if(units>maxWork-work)throw new InvalidDataException("Text replacement work limit exceeded.");work+=units;}
        void Point(double px,double py)
        {
            Charge(1);if(hull.Count>=200000)throw new InvalidDataException("Replacement control-hull limit exceeded.");var p=matrix.Transform(new(px,py));
            if(!double.IsFinite(p.X)||!double.IsFinite(p.Y)||p.X<0||p.Y<0||p.X>boundary.Width||p.Y>boundary.Height)throw new NotSupportedException("Replacement ink or advance overflows the original Boundary; automatic reflow/shrink is not implemented.");
            hull.Add(new(p.X+boundary.X,p.Y+boundary.Y));
        }
        for(var codeIndex=0;codeIndex<codes.Length;codeIndex++)
        {
            var code=codes[codeIndex];double? x=code.Attribute("X")is{}cx?OfdXml.ParseNumber(cx.Value):null;double? y=code.Attribute("Y")is{}cy?OfdXml.ParseNumber(cy.Value):null;
            if(x is{}px)anchorX=px;if(y is{}py)anchorY=py;
            if(selectedCodes!=null&&!selectedCodes.Contains(codeIndex)){measured.Add(new(code.Value,x,y,(string?)code.Attribute("DeltaX"),false));continue;}
            var text=texts[codeIndex];var cursor=anchorX;var advances=new List<double>();Point(anchorX,anchorY);var remaining=text.AsSpan();
            while(!remaining.IsEmpty)
            {
            Charge(1);if(Rune.DecodeFromUtf16(remaining,out var rune,out var consumed)!=OperationStatus.Done)throw new ArgumentException("Replacement text contains invalid UTF16.");remaining=remaining[consumed..];var cp=rune.Value;
            if(!(cp is >=0x20 and <=0x24f or >=0x3000 and <=0x303f or >=0x3400 and <=0x9fff or >=0xff01 and <=0xff60 or >=0xffe0 and <=0xffe6 or >=0x20000 and <=0x323af)||Rune.GetUnicodeCategory(rune)is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format or UnicodeCategory.Control)throw new NotSupportedException("Replacement supports plain printable Latin/Han only; shaping, marks and BiDi are unsupported.");
            var glyph=font.GetGlyphId(cp);if(glyph==0)throw new NotSupportedException($"Replacement font has no glyph for U+{cp:X}.");
            if(!outlines.TryGetValue(glyph,out var outline)){outline=font.GetOutline(glyph);Charge(outline.DecodingWork+outline.Commands.Count);outlines.Add(glyph,outline);}
            var scale=size/font.UnitsPerEm;
            var glyphMatrix=TextOrientation.GlyphMatrix(direction,scale,horizontal,new(cursor,anchorY));
            foreach(var command in outline.Commands)for(var i=0;i<command.Values.Count;i+=2){if(direction==0)Point(cursor+command.Values[i]*scale*horizontal,anchorY-command.Values[i+1]*scale);else{var p=glyphMatrix.Transform(new(command.Values[i],command.Values[i+1]));Point(p.X,p.Y);}}
            var advance=font.GetGlyphMetrics(glyph).AdvanceWidth*scale*horizontal;cursor+=advance;if(!double.IsFinite(cursor))throw new InvalidDataException("Replacement advance overflow.");advances.Add(advance);
            anyGlyph=true;
            }
            Point(cursor,anchorY);var deltas=advances.Count<=1?null:string.Join(' ',advances.Take(advances.Count-1).Select(OfdXml.Number));measured.Add(new(text,x,y,deltas));
        }
        if(!anyGlyph){var emptyCheck=font.GetOutline(0);Charge(emptyCheck.DecodingWork+emptyCheck.Commands.Count);}
        return(new(Array.AsReadOnly(measured.ToArray()),Array.AsReadOnly(hull.ToArray())),work);
    }
    internal void Apply(XElement graphic)
    {
        var old=graphic.Elements(OfdXml.Namespace+"TextCode").ToArray();if(old.Length!=Codes.Count)throw new InvalidDataException("TextCode count changed during resource import.");
        for(var i=0;i<old.Length;i++)if(Codes[i].Replace)
        {
            if(Codes[i].KeepPositions)old[i].Value=Codes[i].Text;
            else old[i].ReplaceWith(Codes[i].ToXml());
        }
    }
}
