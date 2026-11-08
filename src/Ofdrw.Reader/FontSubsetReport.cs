using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Reader;

public sealed record FontSubsetReportLimits(int MaxSources=4096,int MaxTextObjects=20000,int MaxScalars=200000,int MaxFonts=128,long MaxWork=2000000,int MaxListedGlyphIds=131072);

/// <summary>Read-only usage aggregate for one resolved embedded font (identified by package data path
/// and face index). Glyph counts come from the parsed font; used glyph/scalar counts and missing-glyph
/// diagnostics come from declared text only. No font bytes are rewritten and no subset is produced.</summary>
public sealed record FontSubsetUsage(OfdId FontId,string FontDataPath,int? FaceIndex,string FontName,string? FamilyName,bool IsCff,
    int GlyphCount,int UsedGlyphCount,int UsedUnicodeScalars,int MissingGlyphScalars,bool HasExplicitGlyphTransforms,bool CanEmbedOutlines)
{
    /// <summary>Sorted distinct glyph IDs observed for this font, bounded by MaxListedGlyphIds.</summary>
    public IReadOnlyList<ushort> UsedGlyphIds {get;init;}=Array.Empty<ushort>();
}

/// <summary>Bounded read-only font-subset usage report. <see cref="SubsetWritingSupported"/> is false:
/// this round only enumerates usage/preconditions and never writes a subset font or mutates the document.</summary>
public sealed record FontSubsetReport(int DocumentIndex,int PageCount,int TemplateCount,int SourceCount,int TextObjectCount,
    long UnicodeScalars,int FontCount,bool ReadOnly,bool SubsetWritingSupported,IReadOnlyList<FontSubsetUsage> Fonts)
{
    public int PageTextObjects {get;init;}
    public int TemplateTextObjects {get;init;}
    public int CompositeTextObjects {get;init;}
    public int AnnotationTextObjects {get;init;}
    public int CompositeInstanceCount {get;init;}
    public int AnnotationInstanceCount {get;init;}
}

public sealed partial class OfdReader
{
    /// <summary>Enumerates embedded fonts referenced by page and first-level template TextObjects and
    /// aggregates declared Unicode/glyph usage. Missing font declarations, missing embedded data,
    /// malformed fonts and exceeded limits refuse explicitly. Annotations, composites, system fonts
    /// and PDF/image text are outside this bounded report; no text content is exposed.</summary>
    public FontSubsetReport ReadFontSubsetReport(int documentIndex=0,FontSubsetReportLimits? limits=null)
    {
        EnsureOpen();limits??=new();
        if(documentIndex<0||documentIndex>=Root.Documents.Count)throw new ArgumentOutOfRangeException(nameof(documentIndex));
        if(limits.MaxSources is <1 or >8192||limits.MaxTextObjects is <1 or >100000||limits.MaxScalars is <1 or >1000000||limits.MaxFonts is <1 or >1024||limits.MaxWork is <1 or >16000000||limits.MaxListedGlyphIds is <1 or >262144)throw new ArgumentOutOfRangeException(nameof(limits));
        var document=GetDocument(documentIndex);var pages=document.Pages.Count;var templates=document.Templates;
        if(pages>1000||templates.Count>1024)throw new InvalidDataException("Font subset report page/template limit exceeded.");
        long work=0;var textObjects=0;var scalars=0;var sources=0;
        void Charge(long n){if(n>limits.MaxWork-work)throw new InvalidDataException("Font subset report work budget exceeded.");work+=n;}
        var fonts=new Dictionary<(string Path,int? Face),FontUsageBuilder>(ValueTupleComparer.Instance);
        FontUsageBuilder Font(OfdId id,ResourceCatalog catalog)
        {
            FontResource descriptor;ResolvedEmbeddedFont resolved;try{descriptor=catalog.GetFont(id);resolved=catalog.ResolveEmbeddedFont(id);}catch(KeyNotFoundException e){throw new InvalidDataException("TextObject font reference is not declared in its resource scope.",e);}var key=(resolved.Path,resolved.FaceIndex);
            Charge(4);
            if(!fonts.TryGetValue(key,out var builder))
            {
                if(fonts.Count>=limits.MaxFonts)throw new InvalidDataException("Font subset report font limit exceeded.");
                builder=new FontUsageBuilder(id,resolved.Path,resolved.FaceIndex,descriptor.FontName,descriptor.FamilyName,resolved.Font);
                fonts.Add(key,builder);
            }
            return builder;
        }
        var pageText=0;var templateText=0;var compositeText=0;var annotationText=0;var compositeInstances=0;var annotationInstances=0;
        void ProcessText(XElement text,ResourceCatalog catalog,string category)
        {
            Charge(1);if(++textObjects>limits.MaxTextObjects)throw new InvalidDataException("Font subset report TextObject limit exceeded.");
            switch(category){case"page":pageText++;break;case"template":templateText++;break;case"composite":compositeText++;break;default:annotationText++;break;}
            var fontId=OfdId.Parse(text.RequireAttribute("Font"));var builder=Font(fontId,catalog);
            foreach(var mapping in TextGlyphMappings.Read(text,65535,Charge).Values)
            {
                Charge(1);builder.HasExplicitGlyphTransforms=true;
                if(mapping.Expansion is{}expanded){foreach(var glyph in expanded){Charge(1);builder.UsedGlyphs.Add(glyph);}}
                else builder.UsedGlyphs.Add(mapping.Glyph);
            }
            foreach(var code in text.Elements(OfdXml.Namespace+"TextCode"))
            {
                foreach(var rune in code.Value.EnumerateRunes())
                {
                    Charge(1);if(++scalars>limits.MaxScalars)throw new InvalidDataException("Font subset report Unicode scalar limit exceeded.");
                    builder.UsedUnicode.Add(rune.Value);
                    var glyph=builder.Font.GetGlyphId(rune.Value);if(glyph==0)builder.MissingGlyphs.Add(rune.Value);else builder.UsedGlyphs.Add(glyph);
                }
            }
        }
        void Source(string part,ResourceCatalog catalog,string category)
        {
            Charge(1);if(++sources>limits.MaxSources)throw new InvalidDataException("Font subset report source limit exceeded.");
            var xml=ReadXmlPart(part);
            foreach(var text in xml.Descendants(OfdXml.Namespace+"TextObject"))ProcessText(text,catalog,category);
        }
        for(var page=1;page<=pages;page++)
        {
            var pageCatalog=GetPageResources(page,documentIndex);Source(GetPagePath(page,documentIndex),pageCatalog,"page");
            foreach(var scene in GetRenderableSequence(page,documentIndex).Where(s=>!s.IsAnnotation&&s.CompositeOwnerId!=null))
            {
                Charge(1);if(++compositeInstances>limits.MaxSources)throw new InvalidDataException("Font subset report composite instance limit exceeded.");
                foreach(var graphic in scene.Layer.Objects)if(graphic.Kind=="TextObject")ProcessText(graphic.ToXml(),scene.Resources,"composite");
            }
            foreach(var appearance in GetPageAnnotationAppearances(page,documentIndex))
            {
                Charge(1);if(++annotationInstances>limits.MaxSources)throw new InvalidDataException("Font subset report annotation instance limit exceeded.");
                foreach(var graphic in appearance.DrawingObjects)if(graphic.Kind=="TextObject")ProcessText(graphic.ToXml(),pageCatalog,"annotation");
            }
        }
        foreach(var template in templates)Source(GetTemplatePath(template.Id,documentIndex),GetTemplateResources(template.Id,documentIndex),"template");
        var listed=0;var usages=fonts.Values.OrderBy(f=>f.Path,StringComparer.Ordinal).ThenBy(f=>f.FaceIndex).Select(f=>{
            listed=checked(listed+f.UsedGlyphs.Count);if(listed>limits.MaxListedGlyphIds)throw new InvalidDataException("Font subset report glyph ID list limit exceeded.");
            return new FontSubsetUsage(f.FontId,f.Path,f.FaceIndex,f.FontName,f.FamilyName,f.Font.IsCff,f.Font.GlyphCount,f.UsedGlyphs.Count,
                f.UsedUnicode.Count,f.MissingGlyphs.Count,f.HasExplicitGlyphTransforms,f.Font.CanEmbedOutlines)
                {UsedGlyphIds=Array.AsReadOnly(f.UsedGlyphs.Order().ToArray())};
        }).ToArray();
        return new(documentIndex,pages,templates.Count,sources,textObjects,scalars,usages.Length,true,false,Array.AsReadOnly(usages))
            {PageTextObjects=pageText,TemplateTextObjects=templateText,CompositeTextObjects=compositeText,AnnotationTextObjects=annotationText,CompositeInstanceCount=compositeInstances,AnnotationInstanceCount=annotationInstances};
    }

    private sealed class FontUsageBuilder
    {
        internal FontUsageBuilder(OfdId fontId,string path,int? faceIndex,string name,string? family,Ofdrw.Font.SfntFont font)
        {FontId=fontId;Path=path;FaceIndex=faceIndex;FontName=name;FamilyName=family;Font=font;}
        internal OfdId FontId{get;}
        internal string Path{get;}
        internal int? FaceIndex{get;}
        internal string FontName{get;}
        internal string? FamilyName{get;}
        internal Ofdrw.Font.SfntFont Font{get;}
        internal HashSet<ushort> UsedGlyphs{get;}=[];
        internal HashSet<int> UsedUnicode{get;}=[];
        internal HashSet<int> MissingGlyphs{get;}=[];
        internal bool HasExplicitGlyphTransforms{get;set;}
    }

    private sealed class ValueTupleComparer : IEqualityComparer<(string Path,int? Face)>
    {
        internal static readonly ValueTupleComparer Instance=new();
        public bool Equals((string Path,int? Face)x,(string Path,int? Face)y)=>string.Equals(x.Path,y.Path,StringComparison.Ordinal)&&x.Face==y.Face;
        public int GetHashCode((string Path,int? Face)key)=>HashCode.Combine(StringComparer.Ordinal.GetHashCode(key.Path),key.Face);
    }
}
