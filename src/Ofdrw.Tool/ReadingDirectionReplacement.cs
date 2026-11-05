using System.Buffers;
using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;

namespace Ofdrw.Tool;

internal sealed partial record TextReplacement
{
    internal static TextReplacement AlongReadingDirection(GraphicObject graphic,XElement xml,XElement[] codes,IReadOnlyList<string> texts,SfntFont font,Action<int> charge,Func<ushort,GlyphOutline> outline)
    {
        var read=TextOrientation.ParseReading((string?)xml.Attribute("ReadDirection"));
        var character=TextOrientation.Parse((string?)xml.Attribute("CharDirection"));
        var size=OfdXml.ParseNumber(xml.RequireAttribute("Size"));var hscale=xml.Attribute("HScale") is{}h?OfdXml.ParseNumber(h.Value):1;
        if(size<=0||size>1000||hscale<1e-6||hscale>100||!font.CanEmbedOutlines)throw new NotSupportedException("Reading-axis replacement requires bounded size/HScale and an embeddable outline font.");
        var vertical=read is 90 or 270;var sign=read is 180 or 270?-1d:1d;
        var widths=read%180==character%180;var following=widths&&read!=character;
        var output=new List<MeasuredTextCode>();
        void Delta(string? raw)
        {
            if(raw==null)return;if(raw.Length>65536)throw new InvalidDataException("Source delta length exceeded.");
            var tokens=raw.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);charge(tokens.Length);var count=0;
            for(var i=0;i<tokens.Length;i++)
            {
                var repeat=1;if(tokens[i]=="g"){if(i+2>=tokens.Length||!int.TryParse(tokens[++i],NumberStyles.Integer,CultureInfo.InvariantCulture,out repeat)||repeat<1)throw new FormatException("Invalid source delta repetition.");i++;}
                if(repeat>16384-count)throw new InvalidDataException("Source delta expansion exceeds budget.");count+=repeat;charge(repeat);
                if(Math.Abs(OfdXml.ParseNumber(tokens[i]))>1e9)throw new NotSupportedException("Source delta exceeds coordinate bound.");
            }
        }
        for(var ci=0;ci<codes.Length;ci++)
        {
            var code=codes[ci];Delta((string?)code.Attribute("DeltaX"));Delta((string?)code.Attribute("DeltaY"));
            var advances=new List<double>();var rest=texts[ci].AsSpan();
            while(!rest.IsEmpty)
            {
                charge(1);if(advances.Count>=16384)throw new InvalidDataException("Reading-axis replacement scalar budget exceeded.");
                if(Rune.DecodeFromUtf16(rest,out var rune,out var used)!=OperationStatus.Done)throw new ArgumentException("Replacement contains invalid UTF16.");rest=rest[used..];
                var id=font.GetGlyphId(rune.Value);if(id==0)throw new NotSupportedException($"Replacement font lacks U+{rune.Value:X}.");
                advances.Add(font.GetGlyphMetrics(id).AdvanceWidth*(size/font.UnitsPerEm)*hscale);
            }
            // Fixed upstream TextMeasureTool chooses widths only for parallel reading/glyph
            // axes. Opposite directions use the following glyph's width. No canvas initial
            // baseline correction: an editor's existing X/Y already identifies the baseline.
            var offsets=new double[Math.Max(0,advances.Count-1)];charge(offsets.Length);
            for(var i=0;i<offsets.Length;i++)offsets[i]=sign*(widths?advances[i+(following?1:0)]:size);
            var delta=offsets.Length==0?null:string.Join(' ',offsets.Select(OfdXml.Number));
            double? x=code.Attribute("X")is{}cx?OfdXml.ParseNumber(cx.Value):null;
            double? y=code.Attribute("Y")is{}cy?OfdXml.ParseNumber(cy.Value):null;
            var measured=new MeasuredTextCode(texts[ci],x,y,vertical?null:delta){DeltaY=vertical?delta:null};output.Add(measured);
            code.ReplaceWith(measured.ToXml());
        }
        // Reuse the established bounded Unicode, CTM, outline and viewport validation;
        // these temporary code nodes have the new scalar count and explicit new spacing.
        var positioned=KeepPositions(graphic,xml,xml.Elements(OfdXml.Namespace+"TextCode").ToArray(),texts,font,charge,outline);
        return new(output.AsReadOnly(),positioned.SourceHull);
    }
}

public sealed partial class OfdEditor
{
    /// <summary>Replace every direct host TextCode, preserving its declared X/Y baseline
    /// and recomputing explicit DeltaX/Y along ReadDirection. Parallel glyph/reading axes
    /// use embedded horizontal advances (including HScale); perpendicular axes use Size.
    /// Opposing axes use the following glyph advance, matching upstream TextMeasureTool.
    /// Plain filled Latin/Han only. No kerning, vertical substitutions, wrapping, shrinking,
    /// canvas baseline shift, or redaction. Failed attempts retain work/font reservations.</summary>
    public OfdEditor ReplaceTextCodesAlongReadingDirection(int number,OfdId objectId,IReadOnlyList<string> texts)
    {
        ArgumentNullException.ThrowIfNull(texts);if(texts.Count<1||texts.Count>limits.MaxTextCodes)throw new InvalidDataException("Reading-axis replacement code budget exceeded.");
        var snapshot=new string[texts.Count];long chars=0;for(var i=0;i<snapshot.Length;i++){snapshot[i]=texts[i]??throw new ArgumentException("Replacement code is null.");chars+=snapshot[i].Length;if(chars>limits.MaxTextCharacters)throw new InvalidDataException("Reading-axis replacement character budget exceeded.");}
        var selected=SelectObject(number,objectId);var composition=Composition(selected.Page);if(composition.Pieces.Count!=1)throw new NotSupportedException("Mixed page replacement requires Build/reopen first.");
        Charge(selected.Count+1);
        if(composition.Pieces[0].TextReplacements?.ContainsKey(selected.Ordinal)==true)throw new NotSupportedException("Build/reopen before another reading-axis replacement on this object.");
        void Consume(int n){if(n<0||n>limits.MaxOperationWork-work){work=limits.MaxOperationWork;throw new InvalidDataException("Reading-axis replacement work exhausted.");}work+=n;}
        var input=TextReplacement.PositionedSource(selected.Object,snapshot.Length,limits.MaxTextCodes,Consume);
        var font=selected.Page.Reader.GetPageResources(selected.Page.Number,selected.Page.Document).ResolveEmbeddedFont(input.Font).Font;
        if(!replacementFonts.Contains(font)){if(replacementFonts.Count>=limits.MaxFonts||font.DataLength>limits.MaxFontBytes-replacementFontBytes)throw new InvalidDataException("Reading-axis replacement font budget exceeded.");replacementFonts.Add(font);replacementFontBytes+=font.DataLength;}
        GlyphOutline Outline(ushort id)
        {
            var remaining=limits.MaxOperationWork-work;if(remaining<=0)throw new InvalidDataException("Reading-axis outline work exhausted.");work+=remaining;
            var value=font.GetOutline(id);var used=checked(value.DecodingWork+value.Commands.Count);if(used>remaining)throw new InvalidDataException("Reading-axis outline work exceeded.");work-=remaining-used;return value;
        }
        var replacement=TextReplacement.AlongReadingDirection(selected.Object,input.Xml,input.Codes,snapshot,font,Consume,Outline);
        var result=composition.ReplaceText(selected.Ordinal,replacement);Consume(checked((int)(result.TextValidationWork+result.AnnotationValidationWork)));result.ValidateAnnotations(merge);result.ValidateTextFits();result.ValidateLinks();pages[selected.Index]=selected.Page with{Composition=result,Crop=null};return this;
    }
}
