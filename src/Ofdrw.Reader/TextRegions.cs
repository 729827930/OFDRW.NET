using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Reader;

public sealed record TextRegionLimits(int MaxObjects=10000,int MaxCodes=10000,int MaxScalars=100000,
    int MaxSelectedScalars=16384,int MaxHits=4096,long MaxSnapshotCharacters=4*1024*1024,long MaxWork=1000000,long MaxOutputReservationBytes=2*1024*1024);
public sealed record TextRegionUsage(long Queries,long Objects,long Codes,long Scalars,long SelectedScalars,long SnapshotCharacters,long Work);
public readonly record struct TextRegionCharacter(int UnicodeScalar,int Utf16Start,int Utf16Length,Point Baseline);
public sealed record TextRegionHit(string SourcePath,int SourceInstance,OfdId ObjectId,int CodeIndex,bool IsTemplate,int TemplateInstance,
    OfdId? CompositeOwnerId,OfdId? CompositeResourceId,string Text,IReadOnlyList<TextRegionCharacter> Characters);

public sealed partial class OfdReader
{
    private static void RegionCheck(XElement e,string attributes,string children,bool text=false)
    {
        var attrs=attributes.Split(' ',StringSplitOptions.RemoveEmptyEntries);var kids=children.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(e.Name.Namespace!=OfdXml.Namespace||e.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!attrs.Contains(a.Name.LocalName)))||e.Elements().Any(n=>n.Name.Namespace!=OfdXml.Namespace||!kids.Contains(n.Name.LocalName))||!text&&e.Nodes().OfType<XText>().Any(t=>!string.IsNullOrWhiteSpace(t.Value)))throw new NotSupportedException("Unsupported region text XML semantics.");
    }
    private long regionQueries,regionObjects,regionCodes,regionScalars,regionSelected,regionSnapshots,regionWork;
    public TextRegionUsage TextRegionUsage{get{EnsureOpen();return new(regionQueries,regionObjects,regionCodes,regionScalars,regionSelected,regionSnapshots,regionWork);}}
    /// <summary>Source TextCode baseline origins, XML/drawing order, not visible glyph ink or OCR.
    /// Default scope is direct host/PageBlock text; optional supported template/vector instances exclude annotations.
    /// Missing X/Y independently inherit previous declared TextCode origins, including empty codes.
    /// A nonempty code requires both axes to have been established. Whole Unicode scalars are preserved.
    /// Hidden/clipped text remains source text; clip, font shape and paint are not selection predicates.</summary>
    public IReadOnlyList<TextRegionHit> GetPageTextInRegion(int pageNumber,Box region,int documentIndex=0,
        bool includeTemplatesAndComposites=false,TextRegionLimits? limits=null)
        => ReadPageSourceText(pageNumber,region,documentIndex,includeTemplatesAndComposites,limits);
    private static void ValidateTextRegion(Box region)
    {
        region.Validate();
        if(new[]{region.X,region.Y,region.Width,region.Height,region.X+region.Width,region.Y+region.Height}.Any(v=>!double.IsFinite(v)||Math.Abs(v)>1e9))throw new NotSupportedException("Text region bounds must be finite within1000000000mm.");
    }
    private IReadOnlyList<TextRegionHit> ReadPageSourceText(int pageNumber,Box? selectedRegion,int documentIndex,
        bool includeTemplatesAndComposites,TextRegionLimits? limits)
    {
        EnsureOpen();RequireUnrestrictedPermissions(documentIndex,"Source text extraction");if(selectedRegion is{} validated)ValidateTextRegion(validated);var l=limits??new();
        if(l.MaxObjects is<1 or>10000||l.MaxCodes is<1 or>10000||l.MaxScalars is<1 or>100000||l.MaxSelectedScalars is<1 or>16384||l.MaxHits is<1 or>4096||l.MaxSnapshotCharacters is<1 or>4*1024*1024||l.MaxWork is<1 or>1000000||l.MaxOutputReservationBytes is<1 or>2*1024*1024)throw new ArgumentOutOfRangeException(nameof(limits));
        if(regionQueries>=256)throw new InvalidDataException("Reader region query budget exceeded.");regionQueries++;
        long objects=0,codes=0,scalars=0,selected=0,snapshots=0,work=0,reservation=0;var result=new List<TextRegionHit>();
        void Charge(long n=1){if(n>l.MaxWork-work||n>16000000-regionWork)throw new InvalidDataException("Region text work budget exceeded.");work+=n;regionWork+=n;}
        void Object(){Charge();if(objects>=l.MaxObjects||regionObjects>=100000)throw new InvalidDataException("Region text object budget exceeded.");objects++;regionObjects++;}
        void Code(){Charge();if(codes>=l.MaxCodes||regionCodes>=200000)throw new InvalidDataException("Region TextCode budget exceeded.");codes++;regionCodes++;}
        void Scalar(){Charge();if(scalars>=l.MaxScalars||regionScalars>=2000000)throw new InvalidDataException("Region Unicode scalar budget exceeded.");scalars++;regionScalars++;}
        IEnumerable<(string Path,bool Template,int TemplateInstance,OfdId? Owner,OfdId? Resource,GraphicObject Graphic)> Sources()
        {
            if(includeTemplatesAndComposites)
            {foreach(var scene in GetRenderableSequence(pageNumber,documentIndex).Where(s=>!s.IsAnnotation))foreach(var graphic in scene.Layer.Objects)yield return(scene.PagePath,scene.IsTemplate,scene.TemplateInstance,scene.CompositeOwnerId,scene.CompositeResourceId,graphic);}
            else{var path=GetPagePath(pageNumber,documentIndex);foreach(var graphic in GetPage(pageNumber,documentIndex).Objects)yield return(path,false,-1,null,null,graphic);}
        }
        static double Number(string text){var v=OfdXml.ParseNumber(text);if(Math.Abs(v)>1e9)throw new NotSupportedException("Region text coordinate/delta exceeds1000000000mm.");return v;}
        double[] Deltas(string? text,int count)
        {
            if(text?.Length>65536)throw new InvalidDataException("Region delta source length exceeded.");var values=new List<double>();
            if(!string.IsNullOrWhiteSpace(text))
            {
                var tokens=text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);Charge(tokens.Length);
                for(var i=0;i<tokens.Length;i++)
                {
                    var repeats=1;
                    if(tokens[i]=="g")
                    {if(i+2>=tokens.Length||!int.TryParse(tokens[++i],NumberStyles.None,CultureInfo.InvariantCulture,out repeats)||repeats<=0)throw new FormatException("Invalid region delta repetition.");i++;}
                    if(repeats>16384-values.Count)throw new InvalidDataException("Region delta expansion exceeds16384 before allocation.");
                    var value=Number(tokens[i]);Charge(repeats);for(var j=0;j<repeats;j++)values.Add(value);
                }
            }
            while(values.Count<Math.Max(0,count-1)){Charge();values.Add(values.Count==0?0:values[^1]);}return values.ToArray();
        }
        var instance=0;
        foreach(var source in Sources())
        {
            Object();var ordinal=instance++;var graphic=source.Graphic;if(graphic.Kind!="TextObject")continue;
            var cost=graphic.SnapshotCost;if(cost.Characters>l.MaxSnapshotCharacters-snapshots||cost.Characters>64*1024*1024-regionSnapshots)throw new InvalidDataException("Region text XML snapshot budget exceeded before cloning.");snapshots+=cost.Characters;regionSnapshots+=cost.Characters;Charge(cost.Nodes);
            var xml=graphic.ToXml();RegionCheck(xml,"ID Boundary CTM DrawParam LineWidth Alpha Visible Font Size HScale CharDirection ReadDirection Weight Italic Stroke Fill Cap Join DashOffset DashPattern MiterLimit","TextCode CGTransform FillColor StrokeColor Clips Actions");
            _=TextOrientation.Parse((string?)xml.Attribute("CharDirection"));_=TextOrientation.ParseReading((string?)xml.Attribute("ReadDirection"));
            if(xml.Elements(OfdXml.Namespace+"CGTransform").Any())
            {
                var mappings=TextGlyphMappings.Read(xml,65535,Charge);if(!mappings.Values.Any(m=>m.Expansion!=null)||TextOrientation.Parse((string?)xml.Attribute("CharDirection"))!=0||TextOrientation.ParseReading((string?)xml.Attribute("ReadDirection"))!=0)throw new NotSupportedException("Mapped source regions require explicit horizontal scalar expansions.");
                var at=0;foreach(var code in xml.Elements(OfdXml.Namespace+"TextCode")){Charge(1+code.Value.Length);if(code.Value.EnumerateRunes().Count()!=1||code.Attribute("X")==null||code.Attribute("Y")==null||!mappings.TryGetValue(at,out var mapping)||mapping.Length!=code.Value.Length)throw new NotSupportedException("Mapped source regions require whole single-scalar TextCodes with explicit origins.");at+=code.Value.Length;}
            }
            var box=graphic.Boundary??throw new InvalidDataException("Region text object lacks Boundary.");var m=graphic.Style.Transform??AffineMatrix.Identity;
            if(new[]{m.A,m.B,m.C,m.D,m.E,m.F}.Any(v=>Math.Abs(v)>1e6))throw new NotSupportedException("Region text matrix coefficients exceed1000000.");
            var codeIndex=0;double? originX=null,originY=null;
            foreach(var code in xml.Elements(OfdXml.Namespace+"TextCode"))
            {
                Code();RegionCheck(code,"X Y DeltaX DeltaY","",true);var text=code.Value;if(text.Length>32768)throw new InvalidDataException("Region TextCode UTF16 length exceeds32768.");
                var count=0;foreach(var rune in text.EnumerateRunes()){Scalar();count++;}if(count>16384)throw new InvalidDataException("Region TextCode scalar count exceeds16384.");
                var dx=Deltas((string?)code.Attribute("DeltaX"),count);var dy=Deltas((string?)code.Attribute("DeltaY"),count);var index=codeIndex++;
                if(code.Attribute("X")is{}x)originX=Number(x.Value);if(code.Attribute("Y")is{}y)originY=Number(y.Value);
                if(count==0)continue;
                if(originX is not{}sx||originY is not{}sy)throw new NotSupportedException("Region extraction requires both TextCode origin axes to be established before nonempty content.");
                var selectedText=new StringBuilder();var characters=new List<TextRegionCharacter>();var utf16=0;var scalarIndex=0;
                foreach(var rune in text.EnumerateRunes())
                {
                    Charge(8);var px=m.A*sx+m.C*sy+m.E+box.X;var py=m.B*sx+m.D*sy+m.F+box.Y;
                    if(!double.IsFinite(px)||!double.IsFinite(py)||Math.Abs(px)>1e9||Math.Abs(py)>1e9)throw new NotSupportedException("Transformed region text baseline exceeds finite coordinate bounds.");
                    // Difference tests retain a positive sub-ULP extent at a large region origin.
                    if(selectedRegion is not{} region||px>=region.X&&px-region.X<region.Width&&py>=region.Y&&py-region.Y<region.Height)
                    {
                        var extra=128L+rune.Utf16SequenceLength*6L+(characters.Count==0?256+source.Path.Length*6L:0);
                        if(selected>=l.MaxSelectedScalars||regionSelected>=200000||extra>l.MaxOutputReservationBytes-reservation||characters.Count==0&&result.Count>=l.MaxHits)throw new InvalidDataException("Region text selected/output reservation budget exceeded before allocation.");
                        selected++;regionSelected++;reservation+=extra;characters.Add(new(rune.Value,utf16,rune.Utf16SequenceLength,new(px,py)));selectedText.Append(rune.ToString());
                    }
                    utf16+=rune.Utf16SequenceLength;if(++scalarIndex<count){sx+=dx[scalarIndex-1];sy+=dy[scalarIndex-1];if(!double.IsFinite(sx)||!double.IsFinite(sy)||Math.Abs(sx)>1e9||Math.Abs(sy)>1e9)throw new NotSupportedException("Region text accumulated baseline exceeds finite coordinate bounds.");}
                }
                if(characters.Count>0)result.Add(new(source.Path,ordinal,graphic.Id??throw new InvalidDataException("Missing text object ID."),index,source.Template,source.TemplateInstance,source.Owner,source.Resource,selectedText.ToString(),characters.AsReadOnly()));
            }
        }
        return result.AsReadOnly();
    }
}
