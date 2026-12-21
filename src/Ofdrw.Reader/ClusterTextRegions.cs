using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Reader;

/// <summary>One whole multi-source cluster selected by its source baseline origin. Baseline is the
/// TextCode source origin, not per-character or per-glyph position; the whole UTF16 source range is
/// returned once and no output glyph spacing is reinterpreted as source coordinates.</summary>
public sealed record TextClusterRegionHit(string SourcePath,int SourceInstance,OfdId ObjectId,int CodeIndex,bool IsTemplate,int TemplateInstance,
    OfdId? CompositeOwnerId,OfdId? CompositeResourceId,string Text,Point Baseline,int Utf16Length,int SourceScalarCount,int GlyphCount);

public sealed partial class OfdReader
{
    /// <summary>Conservative cluster-region query for the bounded unequal-count multi-source clusters
    /// introduced in increments252/253. A cluster is returned once and whole only when its source
    /// TextCode origin baseline lies inside the half-open region rectangle; output glyph positions are
    /// never used as source coordinates. Equal-count mapped batches, single-scalar expansions and
    /// non-nominal placements keep their existing per-character/refusal contracts.</summary>
    public IReadOnlyList<TextClusterRegionHit> GetPageTextClustersInRegion(int pageNumber,Box region,int documentIndex=0,
        bool includeTemplatesAndComposites=false,TextRegionLimits? limits=null)
    {
        EnsureOpen();RequireUnrestrictedPermissions(documentIndex,"Source cluster text extraction");
        ValidateTextRegion(region);var l=limits??new();
        if(l.MaxObjects is<1 or>10000||l.MaxCodes is<1 or>10000||l.MaxScalars is<1 or>100000||l.MaxSelectedScalars is<1 or>16384||l.MaxHits is<1 or>4096||l.MaxSnapshotCharacters is<1 or>4*1024*1024||l.MaxWork is<1 or>1000000||l.MaxOutputReservationBytes is<1 or>2*1024*1024)throw new ArgumentOutOfRangeException(nameof(limits));
        if(regionQueries>=256)throw new InvalidDataException("Reader region query budget exceeded.");regionQueries++;
        long objects=0,codes=0,scalars=0,selected=0,snapshots=0,work=0,reservation=0;var result=new List<TextClusterRegionHit>();
        void Charge(long n=1){if(n>l.MaxWork-work||n>16000000-regionWork)throw new InvalidDataException("Region text work budget exceeded.");work+=n;regionWork+=n;}
        void Object(){Charge();if(objects>=l.MaxObjects||regionObjects>=100000)throw new InvalidDataException("Region text object budget exceeded.");objects++;regionObjects++;}
        void Code(){Charge();if(codes>=l.MaxCodes||regionCodes>=200000)throw new InvalidDataException("Region TextCode budget exceeded.");codes++;regionCodes++;}
        void Scalar(long n){Charge(n);if(scalars+n>l.MaxScalars||regionScalars+n>2000000)throw new InvalidDataException("Region Unicode scalar budget exceeded.");scalars+=n;regionScalars+=n;}
        IEnumerable<(string Path,bool Template,int TemplateInstance,OfdId? Owner,OfdId? Resource,GraphicObject Graphic)> Sources()
        {
            if(includeTemplatesAndComposites)
            {foreach(var scene in GetRenderableSequence(pageNumber,documentIndex).Where(s=>!s.IsAnnotation))foreach(var graphic in scene.Layer.Objects)yield return(scene.PagePath,scene.IsTemplate,scene.TemplateInstance,scene.CompositeOwnerId,scene.CompositeResourceId,graphic);}
            else{var path=GetPagePath(pageNumber,documentIndex);foreach(var graphic in GetPage(pageNumber,documentIndex).Objects)yield return(path,false,-1,null,null,graphic);}
        }
        static double Number(string text){var v=OfdXml.ParseNumber(text);if(Math.Abs(v)>1e9)throw new NotSupportedException("Region text coordinate/delta exceeds1000000000mm.");return v;}
        var instance=0;
        foreach(var source in Sources())
        {
            Object();var ordinal=instance++;var graphic=source.Graphic;if(graphic.Kind!="TextObject")continue;
            var cost=graphic.SnapshotCost;if(cost.Characters>l.MaxSnapshotCharacters-snapshots||cost.Characters>64*1024*1024-regionSnapshots)throw new InvalidDataException("Region text XML snapshot budget exceeded before cloning.");snapshots+=cost.Characters;regionSnapshots+=cost.Characters;Charge(cost.Nodes);
            var xml=graphic.ToXml();RegionCheck(xml,"ID Boundary CTM DrawParam LineWidth Alpha Visible Font Size HScale CharDirection ReadDirection Weight Italic Stroke Fill Cap Join DashOffset DashPattern MiterLimit","TextCode CGTransform FillColor StrokeColor Clips Actions");
            if(TextOrientation.Parse((string?)xml.Attribute("CharDirection"))!=0||TextOrientation.ParseReading((string?)xml.Attribute("ReadDirection"))!=0)throw new NotSupportedException("Cluster regions require explicit horizontal text only.");
            IReadOnlyDictionary<int,GlyphSubstitution>? mappings=null;
            if(xml.Elements(OfdXml.Namespace+"CGTransform").Any())
            {
                foreach(var element in xml.Elements(OfdXml.Namespace+"CGTransform"))
                {
                    var declaration=OfdGlyphTransform.Parse(element,Charge);
                    if(declaration.GlyphCount>1&&declaration.CodeCount==declaration.GlyphCount)throw new NotSupportedException("Equal-count mapped clusters have ambiguous source region assignment; only whole unequal-count multi-source clusters are exposed.");
                }
                mappings=TextGlyphMappings.Read(xml,65535,Charge);
                if(!mappings.Values.Any(m=>m.Expansion!=null))continue;
                foreach(var mapping in mappings.Values)
                {
                    Charge(1);
                    if(mapping.Expansion==null&&mapping.Length>1)throw new NotSupportedException("Equal-count glyph mappings have ambiguous source region assignment; use the per-character API or a whole unequal-count cluster.");
                    if(mapping.Expansion!=null&&mapping.Length>=2&&mapping.Expansion.Count<2)throw new InvalidDataException("Multi-source cluster requires at least two output glyphs.");
                }
            }
            if(mappings==null)continue;
            var box=graphic.Boundary??throw new InvalidDataException("Region text object lacks Boundary.");var m=graphic.Style.Transform??AffineMatrix.Identity;
            if(new[]{m.A,m.B,m.C,m.D,m.E,m.F}.Any(v=>Math.Abs(v)>1e6))throw new NotSupportedException("Region text matrix coefficients exceed1000000.");
            var codeIndex=0;long textStart=0;double? originX=null,originY=null;
            foreach(var code in xml.Elements(OfdXml.Namespace+"TextCode"))
            {
                Code();RegionCheck(code,"X Y DeltaX DeltaY","",true);var text=code.Value;if(text.Length>32768)throw new InvalidDataException("Region TextCode UTF16 length exceeds32768.");
                var scalarCount=0;foreach(var rune in text.EnumerateRunes()){Scalar(1);scalarCount++;}if(scalarCount>16384)throw new InvalidDataException("Region TextCode scalar count exceeds16384.");
                var index=codeIndex++;
                if(code.Attribute("X")is{}x)originX=Number(x.Value);if(code.Attribute("Y")is{}y)originY=Number(y.Value);
                if(text.Length==0){continue;}
                if(mappings.TryGetValue((int)textStart,out var map)&&map.Expansion!=null&&map.Length>=2)
                {
                    if(scalarCount<2||map.Length!=text.Length||map.Expansion.Count==text.Length)throw new NotSupportedException("Only complete unequal-count multi-source clusters have conservative region hits.");
                    if(originX is not{}sx||originY is not{}sy)throw new NotSupportedException("Cluster regions require both TextCode origin axes.");
                    var px=m.A*sx+m.C*sy+m.E+box.X;var py=m.B*sx+m.D*sy+m.F+box.Y;
                    if(!double.IsFinite(px)||!double.IsFinite(py)||Math.Abs(px)>1e9||Math.Abs(py)>1e9)throw new NotSupportedException("Transformed cluster baseline exceeds finite coordinate bounds.");
                    if(px>=region.X&&px-region.X<region.Width&&py>=region.Y&&py-region.Y<region.Height)
                    {
                        var extra=256L+text.Length*6L+source.Path.Length*6L;
                        if(selected+scalarCount>l.MaxSelectedScalars||regionSelected+scalarCount>200000||extra>l.MaxOutputReservationBytes-reservation||result.Count>=l.MaxHits)throw new InvalidDataException("Cluster region selected/output reservation budget exceeded before allocation.");
                        selected+=scalarCount;regionSelected+=scalarCount;reservation+=extra;
                        result.Add(new(source.Path,ordinal,graphic.Id??throw new InvalidDataException("Missing text object ID."),index,source.Template,source.TemplateInstance,source.Owner,source.Resource,text,new Point(px,py),text.Length,scalarCount,map.Expansion.Count));
                    }
                }
                textStart+=text.Length;
            }
        }
        return result.AsReadOnly();
    }
}
