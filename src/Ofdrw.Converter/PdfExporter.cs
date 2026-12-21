using System.Text;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Reader;

namespace Ofdrw.Converter;

/// <summary>SourceCircles explicitly expands the bounded unfilled polyline
/// Round [0,gap] subset. PdfDashes retains the existing PDF stroke operators.</summary>
public enum PdfRoundDotMode { PdfDashes=0, SourceCircles=1 }

/// <summary>PageIndexes is a zero-based ordered sequence within one selected document.
/// Null/empty keeps the existing all-pages behavior. Repeats are retained; navigation
/// targets the first exported occurrence and missing destinations refuse.</summary>
public sealed record PdfExportOptions(bool FlattenAnnotations=false,bool EmbedAttachments=false,bool EmbedCustomTags=false)
{
    public IReadOnlyList<int>? PageIndexes {get;init;}
    /// <summary>Prefix every emitted named destination with doc{one-based source document index}/.
    /// Resolves cross-document name collisions explicitly; source names and outline titles stay unchanged.</summary>
    public bool NamespaceBookmarks {get;init;}
    public ImageSourceMode ImageSources {get;init;}=ImageSourceMode.RejectSubstitution;
    /// <summary>Explicitly tolerate a bounded passive Document/Extensions subtree and drop it from static PDF output. Absent consent refuses rather than silently discarding business XML.</summary>
    public bool OmitDocumentExtensions {get;init;}
    public TextAdvanceMode TextAdvances {get;init;}=TextAdvanceMode.DeclaredOffsets;
    public PdfRoundDotMode RoundDots {get;init;}=PdfRoundDotMode.PdfDashes;
    /// <summary>Explicit local-mm curve flattening for SourceCircles only.
    /// Null keeps strict polyline admission; this is not exact arc length.</summary>
    public double? RoundDotFlatnessMm {get;init;}
    /// <summary>Opt-in visual StampAnnot/SESeal picture composition on signed OFDs without signature verification.</summary>
    public bool FlattenSignatures {get;init;}
    /// <summary>Opt-in binary TrueType/CIDFontType2 embedding for horizontal TrueType text instead of Type3 outlines.</summary>
    public bool EmbedTrueTypeFonts {get;init;}
    /// <summary>Opt-in support for exporting <c>OFD-A</c> and <c>OFD-H</c> (GB/T 48666-2026) documents alongside <c>OFD</c>.</summary>
    public bool AllowExtendedDocTypes {get;init;}
    /// <summary>Opt-in interactive PDF <c>/Annots</c> export for <c>Ink</c>, <c>PolyLine</c>, and <c>Polygon</c> annotations.</summary>
    public bool ExportInteractiveAnnotations {get;init;}
    /// <summary>Opt-in advanced graphics export (Gouraud/LaGouraud Type 4/5 mesh shadings and non-concentric Type 3 radial shadings).</summary>
    public bool EnableAdvancedGraphics {get;init;}
}

/// <summary>Bounded original PDF1.7 export: visible vector glyph Forms plus an invisible Type3/Unicode
/// searchable text layer, paths/strokes and PNG/JPEG/BMP/GIF images.
/// Unsupported visual/document features fail before an output stream/file is written. Not PDF/A or full OFD parity.</summary>
public static class PdfExporter
{
    private const double PointsPerMm=72d/25.4;
    public static byte[] Build(OfdReader reader,int? documentIndex=null,bool flattenAnnotations=false,bool embedAttachments=false) => new Export(reader,flattenAnnotations,embedAttachments,false).Build(documentIndex);
    public static byte[] BuildWithOptions(OfdReader reader,PdfExportOptions options,int? documentIndex=null)
    {ArgumentNullException.ThrowIfNull(options);return new Export(reader,options.FlattenAnnotations,options.EmbedAttachments,options.EmbedCustomTags,options.PageIndexes,options.TextAdvances,options.RoundDots,options.RoundDotFlatnessMm,options.NamespaceBookmarks,options.ImageSources,options.OmitDocumentExtensions,options.FlattenSignatures,options.EmbedTrueTypeFonts,options.AllowExtendedDocTypes,options.ExportInteractiveAnnotations,options.EnableAdvancedGraphics).Build(documentIndex);}
    public static void WriteWithOptions(OfdReader reader,Stream output,PdfExportOptions options,int? documentIndex=null)
    {ArgumentNullException.ThrowIfNull(output);var bytes=BuildWithOptions(reader,options,documentIndex);output.Write(bytes);}
    public static void WriteWithOptions(OfdReader reader,string path,PdfExportOptions options,int? documentIndex=null)
    {
        var target=Path.GetFullPath(path);if(File.Exists(target))throw new IOException("PDF target already exists.");var bytes=BuildWithOptions(reader,options,documentIndex);var temporary=Path.Combine(Path.GetDirectoryName(target)!,".ofdrw-pdf-"+Guid.NewGuid().ToString("N")+".tmp");
        try{using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(bytes);File.Move(temporary,target,false);}finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
    public static void Write(OfdReader reader,Stream output,int? documentIndex=null,bool flattenAnnotations=false,bool embedAttachments=false)
    {
        ArgumentNullException.ThrowIfNull(output);var bytes=Build(reader,documentIndex,flattenAnnotations,embedAttachments);output.Write(bytes);
    }
    public static void Write(OfdReader reader,string path,int? documentIndex=null,bool flattenAnnotations=false,bool embedAttachments=false)
    {
        var target=Path.GetFullPath(path);if(File.Exists(target))throw new IOException("PDF target already exists.");
        var bytes=Build(reader,documentIndex,flattenAnnotations,embedAttachments);var temporary=Path.Combine(Path.GetDirectoryName(target)!,".ofdrw-pdf-"+Guid.NewGuid().ToString("N")+".tmp");
        try { using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(bytes);File.Move(temporary,target,false); }
        finally { if(File.Exists(temporary))File.Delete(temporary); }
    }
    internal static void Check(XElement element,string attributes,string children)
    {
        var attrs=attributes.Split(' ',StringSplitOptions.RemoveEmptyEntries);var names=children.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(element.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!attrs.Contains(a.Name.LocalName))) || element.Elements().Any(e=>e.Name.Namespace!=OfdXml.Namespace||!names.Contains(e.Name.LocalName)))throw new NotSupportedException($"PDF export does not support {element.Name.LocalName} property/child.");
        foreach(var name in names.Intersect(new[]{"DocInfo","DocRoot","Permissions","VPreferences","CommonData","Pages","Content","AbbreviatedData","FillColor","StrokeColor","Clips","Glyphs","MaxUnitID","PageArea","DefaultCS","PhysicalBox","ApplicationBox","ContentBox","BleedBox"}))
            if(element.Elements(OfdXml.Namespace+name).Skip(1).Any())throw new InvalidDataException($"Duplicate PDF source {name}.");
    }
    private static bool Bool(XElement e,string attr,bool fallback)=>e.Attribute(attr)is{}a?XmlConvert.ToBoolean(a.Value):fallback;
    internal static void AppendPath(StringBuilder output,PathData path,AffineMatrix? transform=null)
    {
        foreach(var command in PathGeometry.ToCubics(path).Commands)
        {
            var values=command.Operands.ToArray();
            if(transform is{}matrix)for(var i=0;i<values.Length;i+=2){var p=matrix.Transform(new(values[i],values[i+1]));values[i]=p.X;values[i+1]=p.Y;}
            output.AppendLine(string.Join(' ',values.Select(PdfFile.Number))+(values.Length>0?" ":"")+(command.Operator switch { "M"=>"m", "L"=>"l", "B"=>"c", "C"=>"h", _=>throw new InvalidOperationException("Unexpected converted path.") }));
            if(output.Length>16*1024*1024)throw new InvalidDataException("PDF content length limit exceeded.");
        }
    }
    private sealed class Export
    {
        private readonly OfdReader reader;
        private readonly bool flattenAnnotations;
        private readonly bool embedAttachments;
        private readonly bool embedCustomTags;
        private readonly bool omitDocumentExtensions;
        private readonly bool flattenSignatures;
        private readonly bool embedTrueTypeFonts;
        private readonly bool allowExtendedDocTypes;
        private readonly bool exportInteractiveAnnotations;
        private readonly bool enableAdvancedGraphics;
        private readonly Dictionary<int, List<int>> interactiveAnnotsByPage = [];
        private sealed class TtfEmbedEntry(string name,int fontId,Ofdrw.Font.SfntFont font,byte[] rawBytes)
        {
            internal readonly string Name=name;
            internal readonly int FontId=fontId;
            internal readonly Ofdrw.Font.SfntFont Font=font;
            internal readonly byte[] RawBytes=rawBytes;
            internal readonly SortedDictionary<ushort,string> UsedGids=new();
        }
        private readonly Dictionary<Ofdrw.Font.SfntFont,TtfEmbedEntry> embeddedTtfFonts=[];
        private readonly int[]? selectedPages;
        private readonly PdfRoundDotMode roundDots;
        private readonly double? roundDotFlatness;
        private readonly PdfFile file=new();
        private readonly PdfFonts fonts;
        private readonly PdfAttachments attachments;
        private readonly PdfNavigation navigation;
        private readonly PdfObjectLinks links;
        private readonly Dictionary<(int Fill,int Stroke),(string Name,int Id)> alphas=[];
        private readonly Dictionary<string,(string Name,int Id,bool Isolated,string Format)> images=new(StringComparer.Ordinal);
        private readonly Dictionary<(string Source,string Mask),(string Name,int Id,string Format)> maskedImages=[];
        private readonly Dictionary<string,(string Name,int Id)> isolatedImages=new(StringComparer.Ordinal);
        private readonly Dictionary<string,(string Name,int Id)> stampImages=new(StringComparer.Ordinal);
        private readonly List<(int Page,int Content,Box Box,PageArea Area)> pages=[];
        private readonly List<(string Name,int Id)> clipStates=[];
        private readonly Dictionary<object,(string Name,int Id)> shadings=[];
        private readonly Dictionary<(ResolvedTilingPattern Pattern,AffineMatrix Matrix),(string Name,int Id)> patterns=[];
        private long patternCells;
        private long permissionMetadataCharacters,viewMetadataCharacters;
        private Box currentPageBox;
        private readonly ImageSourceMode imageSources;
        private long work,imagePixels;
        private int objectCount;
        internal Export(OfdReader reader,bool flattenAnnotations,bool embedAttachments,bool embedCustomTags,IReadOnlyList<int>? pageIndexes=null,TextAdvanceMode textAdvances=TextAdvanceMode.DeclaredOffsets,PdfRoundDotMode roundDots=PdfRoundDotMode.PdfDashes,double? roundDotFlatness=null,bool namespaceBookmarks=false,ImageSourceMode imageSources=ImageSourceMode.RejectSubstitution,bool omitDocumentExtensions=false,bool flattenSignatures=false,bool embedTrueTypeFonts=false,bool allowExtendedDocTypes=false,bool exportInteractiveAnnotations=false,bool enableAdvancedGraphics=false)
        {
            if(!Enum.IsDefined(imageSources))throw new ArgumentOutOfRangeException(nameof(imageSources));this.imageSources=imageSources;
            if(!Enum.IsDefined(roundDots))throw new ArgumentOutOfRangeException(nameof(roundDots));this.roundDots=roundDots;
            if(roundDotFlatness is{}flatness&&(roundDots!=PdfRoundDotMode.SourceCircles||!double.IsFinite(flatness)||flatness is<.00001 or>.1))throw new ArgumentOutOfRangeException(nameof(roundDotFlatness),"Source circle curve flatness requires explicit SourceCircles and0.00001..0.1 local mm.");this.roundDotFlatness=roundDotFlatness;
            if(!Enum.IsDefined(textAdvances))throw new ArgumentOutOfRangeException(nameof(textAdvances));
            ArgumentNullException.ThrowIfNull(reader);var count=pageIndexes?.Count??0;
            if(count is<0 or>1000)throw new InvalidDataException("PDF selection occurrence limit1000 exceeded.");
            if(count>0){selectedPages=new int[count];for(var i=0;i<count;i++){var n=pageIndexes![i];if(n<0)throw new ArgumentOutOfRangeException(nameof(pageIndexes),"PDF page indexes start at zero.");selectedPages[i]=n;}}
            this.reader=reader;this.flattenAnnotations=flattenAnnotations;this.embedAttachments=embedAttachments;this.embedCustomTags=embedCustomTags;this.omitDocumentExtensions=omitDocumentExtensions;this.flattenSignatures=flattenSignatures;this.embedTrueTypeFonts=embedTrueTypeFonts;this.allowExtendedDocTypes=allowExtendedDocTypes;this.exportInteractiveAnnotations=exportInteractiveAnnotations;this.enableAdvancedGraphics=enableAdvancedGraphics;fonts=new(file,Charge,textAdvances);attachments=new(file,reader);navigation=new(file,reader,namespaceBookmarks);links=new(file,reader,navigation);
        }
        private void Charge(long units){work+=units;if(work>128*1024*1024)throw new InvalidDataException("PDF work limit exceeded.");}
        internal byte[] Build(int? selected)
        {
            var root=reader.ReadXmlPart("OFD.xml").Root!;Check(root,"Version DocType","DocBody");
            if(reader.Root.DocType!="OFD"&&!(allowExtendedDocTypes&&reader.Root.DocType is "OFD-A" or "OFD-H"))throw new NotSupportedException("PDF export expects an OFD document.");
            if(selectedPages!=null&&selected==null&&reader.Root.Documents.Count!=1)throw new ArgumentException("PDF page selection on multiple documents requires an explicit documentIndex.");
            if(selected==null&&reader.Root.Documents.Count>128)throw new InvalidDataException("PDF OFD-document count limit exceeded.");
            var indices=selected is{}d?new[]{d}:Enumerable.Range(0,reader.Root.Documents.Count).ToArray();
            OfdViewPreferences? selectedView=null;var viewObserved=false;
            var catalog=file.Reserve();var pageTree=file.Reserve();var metadata=new StringBuilder("/Producer "+PdfFile.Unicode("OFDRW.NET managed PDF exporter"));
            foreach(var docIndex in indices)
            {
                var prefs=reader.GetViewPreferences(docIndex);
                if(viewObserved&&(selectedView==null?prefs!=null:!selectedView.HasSameEffectiveValues(prefs)))throw new NotSupportedException("PDF has one initial-view catalog; differing OFD document VPreferences require explicit source alignment.");
                if(!viewObserved){selectedView=prefs;viewObserved=true;}
                if(prefs!=null)
                {
                    var raw=OfdXml.CompactText(prefs.ToXml());if(raw.Length>1024*1024-viewMetadataCharacters)throw new InvalidDataException("PDF repeated VPreferences metadata exceeds1MiB.");viewMetadataCharacters+=raw.Length;
                    metadata.Append(' ').Append(PdfFile.Name("OfdVPreferences"+docIndex)).Append(' ').Append(PdfFile.Unicode(raw));
                }
                var document=reader.GetDocument(docIndex);var body=root.Elements(OfdXml.Namespace+"DocBody").ElementAt(docIndex);
                var docSigned=reader.Root.Documents[docIndex].Signatures!=null;
                if(docSigned&&!flattenSignatures)throw new NotSupportedException("PDF export of signed OFD requires explicit signature/appearance handling.");
                Check(body,"","DocInfo DocRoot"+(docSigned&&flattenSignatures?" Signatures":""));
                var docStamps=docSigned&&flattenSignatures?SignatureStampOverlay.Load(reader,docIndex,Charge):Array.Empty<StampOverlayItem>();
                var info=body.Element(OfdXml.Namespace+"DocInfo")!;metadata.Append(' ').Append(PdfFile.Name("OfdDocumentInfo"+docIndex)).Append(' ').Append(PdfFile.Unicode(OfdXml.CompactText(info)));
                if(document.Permissions is{}permission)
                {
                    var text=OfdXml.CompactText(permission.ToXml());if(text.Length>1024*1024-permissionMetadataCharacters)throw new InvalidDataException("PDF repeated permission metadata exceeds1MiB.");permissionMetadataCharacters+=text.Length;
                    metadata.Append(' ').Append(PdfFile.Name("OfdPermissions"+docIndex)).Append(' ').Append(PdfFile.Unicode(text));
                }
                if(docIndex==indices[0]){var model=reader.Root.Documents[docIndex].Info;if(model.Title!=null)metadata.Append(" /Title ").Append(PdfFile.Unicode(model.Title));if(model.Author!=null)metadata.Append(" /Author ").Append(PdfFile.Unicode(model.Author));if(model.Creator!=null)metadata.Append(" /Creator ").Append(PdfFile.Unicode(model.Creator));}
                if(docIndex==indices[0])
                {
                    var model=reader.Root.Documents[docIndex].Info;
                    if(model.Subject!=null)metadata.Append(" /Subject ").Append(PdfFile.Unicode(model.Subject));
                    // Standard display field; exact ordered list/custom values remain
                    // lossless in the existing per-document OfdDocumentInfo XML item.
                    if(model.Keywords!=null)metadata.Append(" /Keywords ").Append(PdfFile.Unicode(string.Join(", ",model.Keywords)));
                }
                if(docIndex==indices[0])
                {
                    var model=reader.Root.Documents[docIndex].Info;
                    if(model.CreationDate is{}created)metadata.Append(" /CreationDate (D:").Append(created.ToString("yyyyMMdd",System.Globalization.CultureInfo.InvariantCulture)).Append(')');
                    if(model.ModificationDate is{}modified)metadata.Append(" /ModDate (D:").Append(modified.ToString("yyyyMMdd",System.Globalization.CultureInfo.InvariantCulture)).Append(')');
                }
                PreflightDocument(docIndex);
                var sequence=selectedPages??Enumerable.Range(0,document.Pages.Count).ToArray();
                if(sequence.Length>1000-pages.Count)throw new InvalidDataException("PDF page count limit exceeded.");
                if(sequence.Any(n=>n>=document.Pages.Count))throw new ArgumentOutOfRangeException(nameof(selectedPages),"PDF page index outside selected document.");
                var exported=new HashSet<int>();
                foreach(var pageIndex in sequence)
                {
                    var number=pageIndex+1;var repeated=!exported.Add(pageIndex);
                    var box=reader.GetPageBox(number,docIndex);var selectedArea=reader.GetPageArea(number,docIndex);ValidateHint(selectedArea.ContentBox,box);ValidateHint(selectedArea.BleedBox,box);
                    if(box.Width<0.01||box.Height<0.01||box.Width>5000||box.Height>5000)throw new NotSupportedException("PDF page dimensions must be0.01..5000mm.");
                    currentPageBox=box;var output=new StringBuilder();var textLayer=new StringBuilder();output.AppendLine($"q {N(PointsPerMm)} 0 0 {N(-PointsPerMm)} {N(-box.X*PointsPerMm)} {N((box.Y+box.Height)*PointsPerMm)} cm");
                    if(reader.GetPageArea(number,docIndex).ApplicationBox is{}application)output.AppendLine($"{N(application.X)} {N(application.Y)} {N(application.Width)} {N(application.Height)} re W n");
                    var host=reader.GetPage(number,docIndex);if(host.Templates.Count>=4096)throw new InvalidDataException("PDF template reference limit exceeded.");
                    foreach(var path in host.Templates.Select(t=>reader.GetTemplatePath(t.Id,docIndex)).Append(reader.GetPagePath(number,docIndex)).Distinct())PreflightPage(path);
                    if(enableAdvancedGraphics)
                    {
                        PdfAdvancedGraphics.ExportPageAdvancedShadings(file,reader,docIndex,number,output,shadings);
                    }
                    else
                    {
                        foreach(var source in reader.GetRenderableSequence(number,docIndex))foreach(var graphic in source.Layer.Objects)
                        {
                            if(++objectCount>100000)throw new InvalidDataException("PDF object-instance limit exceeded.");Charge(1);Draw(output,textLayer,source,graphic);if((long)output.Length+textLayer.Length>16*1024*1024)throw new InvalidDataException("PDF page content limit exceeded.");
                        }
                    }
                    foreach(var stamp in docStamps)
                    {
                        if(stamp.PageRef!=document.Pages[pageIndex].Id)continue;
                        var imgName=StampImageName(stamp);
                        output.AppendLine($"q {N(stamp.Boundary.X)} {N(stamp.Boundary.Y)} {N(stamp.Boundary.Width)} {N(stamp.Boundary.Height)} re W n");
                        if(stamp.Clip is{}clip)output.AppendLine($"{N(stamp.Boundary.X+clip.X)} {N(stamp.Boundary.Y+clip.Y)} {N(clip.Width)} {N(clip.Height)} re W n");
                        output.AppendLine($"{N(stamp.Boundary.Width)} 0 0 {N(stamp.Boundary.Height)} {N(stamp.Boundary.X)} {N(stamp.Boundary.Y)} cm 1 0 0 -1 0 1 cm /{imgName} Do Q");
                    }
                    output.Append(textLayer).AppendLine("Q");if(output.Length>16*1024*1024)throw new InvalidDataException("PDF page content limit exceeded.");Charge(output.Length);pages.Add((file.Reserve(),file.Stream("",output.ToString()),box,selectedArea));navigation.Page(docIndex,document.Pages[number-1].Id,pages[^1].Page,box,repeated);links.Page(pages[^1].Page,docIndex,number,box);
                    if(exportInteractiveAnnotations)interactiveAnnotsByPage[pages[^1].Page]=PdfAdvancedGraphics.BuildInteractiveAnnotations(file,reader,docIndex,number,box);
                }
            }
            if(pages.Count==0)throw new InvalidDataException("PDF export requires at least one page.");fonts.Finish();FinishEmbeddedTtfFonts();
            var noticeIndex=0;foreach(var notice in fonts.Notices())metadata.Append(" /OfdFontNotice").Append(++noticeIndex).Append(' ').Append(PdfFile.Unicode(notice));
            var resources="/Font << "+string.Join(' ',fonts.Resources.Concat(embeddedTtfFonts.Values.Select(t=>(t.Name,Id:t.FontId))).Select(f=>$"/{f.Name} {f.Id} 0 R"))+" >> /XObject << "+string.Join(' ',images.Values.Select(i=>(i.Name,i.Id)).Concat(isolatedImages.Values).Concat(stampImages.Values).Concat(maskedImages.Values.Select(v=>(v.Name,v.Id))).Concat(fonts.OutlineResources).Select(i=>$"/{i.Name} {i.Id} 0 R"))+" >> /ExtGState << "+string.Join(' ',alphas.Values.Select(a=>(a.Name,a.Id)).Concat(clipStates).Select(a=>$"/{a.Name} {a.Id} 0 R"))+" >>";
            if(shadings.Count!=0)resources+=" /Shading << "+string.Join(' ',shadings.Values.Select(v=>$"/{v.Name} {v.Id} 0 R"))+" >>";
            if(patterns.Count!=0)resources+=" /Pattern << "+string.Join(' ',patterns.Values.Select(v=>$"/{v.Name} {v.Id} 0 R"))+" >>";
            var linkAnnotations=links.Finish();
            foreach(var page in pages)
            {
                var annotEntry=linkAnnotations.GetValueOrDefault(page.Page,"");
                if(interactiveAnnotsByPage.TryGetValue(page.Page,out var extras))annotEntry=PdfAdvancedGraphics.MergeAnnotEntry(annotEntry,extras);
                file.Set(page.Page,$"<< /Type /Page /Parent {pageTree} 0 R /MediaBox [0 0 {N(page.Box.Width*PointsPerMm)} {N(page.Box.Height*PointsPerMm)}] {Hint("ArtBox",page.Area.ContentBox,page.Box)} {Hint("BleedBox",page.Area.BleedBox,page.Box)} /OfdPageArea {PdfFile.Unicode(AreaSnapshot(page.Area))} /Resources << {resources} >> /Contents {page.Content} 0 R{annotEntry} >>");
            }
            var viewSyntax=selectedView==null?"":PdfViewPreferences.Catalog(selectedView,pages[0].Page,pages[0].Box,reader.Root.Documents[indices[0]].Info.Title!=null);
            var embeddedNames=attachments.CatalogNameEntries();var nav=navigation.Finish();var entries=embeddedNames+nav.NameEntries;var names=entries.Length==0?"":" /Names <<"+entries+" >>";
            file.Set(pageTree,$"<< /Type /Pages /Count {pages.Count} /Kids [{string.Join(' ',pages.Select(p=>$"{p.Page} 0 R"))}] >>");file.Set(catalog,$"<< /Type /Catalog /Pages {pageTree} 0 R{names}{nav.OutlineEntry}{viewSyntax} >>");return file.Finish(catalog,file.Add("<< "+metadata+" >>"));
        }
        private void FinishEmbeddedTtfFonts()
        {
            foreach(var entry in embeddedTtfFonts.Values)
            {
                var fontData=entry.RawBytes;
                try
                {
                    var used=new HashSet<ushort>(entry.UsedGids.Keys){0};
                    fontData=Ofdrw.Font.TtfSubsetter.Subset(fontData,used).FontBytes;
                }
                catch(Exception ex) when (ex is NotSupportedException or InvalidDataException) { }

                byte[] compressedFont;
                using(var cms=new MemoryStream())
                {
                    using(var zs=new System.IO.Compression.ZLibStream(cms,System.IO.Compression.CompressionLevel.Optimal,leaveOpen:true))
                        zs.Write(fontData);
                    compressedFont=cms.ToArray();
                }
                var fontFileId=file.Stream($"/Length1 {fontData.Length} /Filter /FlateDecode",compressedFont);
                var upm=(double)entry.Font.UnitsPerEm;
                var widths=new StringBuilder("[");
                foreach(var gid in entry.UsedGids.Keys)
                {
                    var adv=(int)Math.Round(entry.Font.GetGlyphMetrics(gid).AdvanceWidth*1000.0/upm);
                    widths.Append($" {gid} [{adv}]");
                }
                widths.Append(" ]");

                var cmap=new StringBuilder("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n");
                var mapped=entry.UsedGids.Where(kv=>kv.Value.Length>0).ToArray();
                if(mapped.Length>0)
                {
                    cmap.Append($"{mapped.Length} beginbfchar\n");
                    foreach(var kv in mapped)
                    {
                        var uBytes=Encoding.BigEndianUnicode.GetBytes(kv.Value);
                        cmap.Append($"<{kv.Key:X4}> <{Convert.ToHexString(uBytes)}>\n");
                    }
                    cmap.Append("endbfchar\n");
                }
                cmap.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
                var toUnicodeId=file.Stream("",cmap.ToString());

                var baseName=$"OFDRW+{entry.Name}";
                var descId=file.Add($"<< /Type /FontDescriptor /FontName /{baseName} /Flags 32 /ItalicAngle 0 /Ascent 800 /Descent -200 /CapHeight 700 /StemV 80 /FontBBox [-200 -300 1200 1000] /FontFile2 {fontFileId} 0 R >>");
                var cidId=file.Add($"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /{baseName} /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor {descId} 0 R /CIDToGIDMap /Identity /DW 1000 /W {widths} >>");
                file.Set(entry.FontId,$"<< /Type /Font /Subtype /Type0 /BaseFont /{baseName} /Encoding /Identity-H /DescendantFonts [{cidId} 0 R] /ToUnicode {toUnicodeId} 0 R >>");
            }
        }
        private void PreflightDocument(int doc)
        {
            var root=reader.ReadXmlPart(reader.GetDocumentPath(doc)).Root!;
            reader.RequireUnrestrictedPermissions(doc,"PDF export");
            if(root.Element(OfdXml.Namespace+"Annotations")!=null&&!flattenAnnotations&&!exportInteractiveAnnotations)throw new NotSupportedException("PDF annotation export requires explicit flattenAnnotations consent; interactive annotation metadata is not exported.");
            if(root.Element(OfdXml.Namespace+"Attachments")!=null&&!embedAttachments)throw new NotSupportedException("PDF attachments require explicit embedAttachments consent; attachments are never silently discarded.");
            if(root.Elements(OfdXml.Namespace+"Attachments").Skip(1).Any())throw new InvalidDataException("Duplicate PDF attachment pointer.");
            if(root.Element(OfdXml.Namespace+"CustomTags")!=null&&!embedCustomTags)throw new NotSupportedException("PDF custom XML requires explicit EmbedCustomTags consent; no business XML is silently discarded.");
            if(root.Element(OfdXml.Namespace+"Extensions")!=null&&!omitDocumentExtensions)throw new NotSupportedException("PDF export requires explicit OmitDocumentExtensions consent for passive Document Extensions; static PDF cannot carry extension XML.");
            Check(root,"","CommonData Permissions VPreferences Pages Outlines Bookmarks"+((flattenAnnotations||exportInteractiveAnnotations)?" Annotations":"")+(embedAttachments?" Attachments":"")+(embedCustomTags?" CustomTags":"")+(omitDocumentExtensions?" Extensions":""));if(!exportInteractiveAnnotations)_=reader.GetAnnotationAppearances(doc);navigation.AddDocument(doc);reader.ValidateAllLinks(doc);
            if(embedAttachments)attachments.AddDocument(doc);
            if(embedCustomTags)attachments.AddCustomTags(doc);
            var common=root.Element(OfdXml.Namespace+"CommonData")??throw new InvalidDataException("Missing CommonData.");
            Check(common,"","MaxUnitID PageArea PublicRes DocumentRes TemplatePage DefaultCS");if(common.Element(OfdXml.Namespace+"PageArea")is{}area)PageArea(area);
            var tree=root.Element(OfdXml.Namespace+"Pages")??throw new InvalidDataException("Missing Pages.");Check(tree,"","Page");foreach(var page in tree.Elements())Check(page,"ID BaseLoc","");
        }
        private static void PageArea(XElement area)
        {
            Check(area,"","PhysicalBox ApplicationBox ContentBox BleedBox");
            foreach(var box in area.Elements())Check(box,"","");
        }
        private static void ValidateHint(Box? hint,Box physical)
        {
            if(hint is not{}h)return;var epsilon=Math.Max(physical.Width,physical.Height)*1e-9;
            if(Math.Min(h.X+h.Width,physical.X+physical.Width)<=Math.Max(h.X,physical.X)||Math.Min(h.Y+h.Height,physical.Y+physical.Height)<=Math.Max(h.Y,physical.Y)||h.X<physical.X-epsilon||h.Y<physical.Y-epsilon||h.X+h.Width>physical.X+physical.Width+epsilon||h.Y+h.Height>physical.Y+physical.Height+epsilon)
                throw new NotSupportedException("PDF ContentBox/BleedBox extending outside PhysicalBox needs further print-semantics handling.");
        }
        private static string Hint(string name,Box? hint,Box physical)
        {
            if(hint is not{}h)return "";var x0=Math.Max(h.X,physical.X);var x1=Math.Min(h.X+h.Width,physical.X+physical.Width);var y0=Math.Max(h.Y,physical.Y);var y1=Math.Min(h.Y+h.Height,physical.Y+physical.Height);
            return $"/{name} [{N((x0-physical.X)*PointsPerMm)} {N((physical.Y+physical.Height-y1)*PointsPerMm)} {N((x1-physical.X)*PointsPerMm)} {N((physical.Y+physical.Height-y0)*PointsPerMm)}]";
        }
        private static string AreaSnapshot(PageArea a)=>$"PhysicalBox={a.PhysicalBox};ApplicationBox={a.ApplicationBox};ContentBox={a.ContentBox};BleedBox={a.BleedBox}";
        private void PreflightPage(string path)
        {
            var root=reader.ReadXmlPart(path).Root!;Check(root,"","Area Template PageRes Content");if(root.Element(OfdXml.Namespace+"Area")is{}area)PageArea(area);
            var content=root.Element(OfdXml.Namespace+"Content");if(content==null)return;Check(content,"","Layer");
            foreach(var layer in content.Elements())Check(layer,"ID Type DrawParam","PageBlock TextObject PathObject ImageObject CompositeObject");
            foreach(var block in content.Descendants(OfdXml.Namespace+"PageBlock"))Check(block,enableAdvancedGraphics?"ID Alpha":"ID","PageBlock TextObject PathObject ImageObject CompositeObject");
        }
        private void Draw(StringBuilder output,StringBuilder textLayer,SceneLayer source,GraphicObject graphic)
        {
            var xml=graphic.ToXml();
            switch(graphic.Kind)
            {
                case "PathObject":Check(xml,"ID Boundary CTM DrawParam LineWidth Alpha Visible Stroke Fill Rule Cap Join DashOffset DashPattern MiterLimit","AbbreviatedData FillColor StrokeColor Clips Actions");break;
                case "TextObject":Check(xml,"ID Boundary CTM DrawParam LineWidth Alpha Visible Font Size HScale CharDirection ReadDirection Weight Italic Stroke Fill","TextCode CGTransform FillColor StrokeColor Clips Actions");break;
                case "ImageObject":Check(xml,"ID Boundary CTM DrawParam Alpha Visible ResourceID ImageMask Substitution","Clips Actions");break;
                default:throw new NotSupportedException($"PDF export does not support {graphic.Name}.");
            }
            foreach(var id in new[]{graphic.Style.DrawParameter,source.Layer.DrawParameter}.OfType<OfdId>())ValidateParameters(source.Resources,id);
            var paint=source.ResolvePaintStyle(graphic);var style=paint.Style;if(!style.Visible)return;var box=graphic.Boundary??throw new InvalidDataException("PDF graphic lacks Boundary.");
            var prefixStart=output.Length;
            output.AppendLine($"q {N(box.X)} {N(box.Y)} {N(box.Width)} {N(box.Height)} re W n");
            var matrix=(graphic.Style.Transform??AffineMatrix.Identity).Then(new(1,0,0,1,box.X,box.Y));
            var fillAlpha=OpacityMath.Product(style.Fill.Alpha,style.Alpha);var strokeAlpha=OpacityMath.Product(style.Stroke.Alpha,style.Alpha);
            Box? rectangularInk=null;
            if(graphic.Kind=="PathObject"&&Bool(xml,"Fill",false)&&!Bool(xml,"Stroke",true)&&fillAlpha==OpacityMath.ProductScale&&paint.PatternFill==null&&paint.AxialFill==null&&paint.RadialFill==null)
            {Charge(128);rectangularInk=SimpleRectangle(graphic.Path!,matrix);if(rectangularInk is{}ink&&!ProofContains(currentPageBox,ink))rectangularInk=null;}
            Clip(output,source.Resources,graphic.Style.Clips,box,graphic.Style.Transform,rectangularInk);
            output.AppendLine(Matrix(matrix)+" cm");
            if(graphic.Kind=="ImageObject")fillAlpha=OpacityMath.Product(255,style.Alpha);
            if(!alphas.TryGetValue((fillAlpha,strokeAlpha),out var alpha)){alpha=("GS"+(alphas.Count+1),file.Add($"<< /Type /ExtGState /ca {N(OpacityMath.Normalize(fillAlpha))} /CA {N(OpacityMath.Normalize(strokeAlpha))} >>"));alphas.Add((fillAlpha,strokeAlpha),alpha);}output.AppendLine($"/{alpha.Name} gs");
            output.AppendLine($"{Color(style.Fill)} rg {Color(style.Stroke)} RG");
            switch(graphic.Kind)
            {
                case "PathObject":
                    if(xml.Elements(OfdXml.Namespace+"AbbreviatedData").Count()!=1)throw new InvalidDataException("PDF Path requires one AbbreviatedData.");
                    Check(xml.Element(OfdXml.Namespace+"AbbreviatedData")!,"","");
                    var fill=Bool(xml,"Fill",false);var stroke=Bool(xml,"Stroke",true);var evenOdd=Rule(xml);var data=graphic.Path!;
                    if(stroke&&roundDots==PdfRoundDotMode.SourceCircles&&style.DashPattern.Any(v=>v==0))
                    {
                        if(fill||!style.Cap.Equals("Round",StringComparison.OrdinalIgnoreCase)||style.DashPattern.Count!=2||style.DashPattern[0]!=0||style.DashPattern[1]<=0)throw new NotSupportedException("Source circle dots require an unfilled Round Path with exactly[0,positive gap].");
                        SourceDotStroke(output,data,style,strokeAlpha);break;
                    }
                    if(fill&&paint.PatternFill is{}pattern)output.AppendLine($"/Pattern cs /{Pattern(pattern,matrix,box)} scn");if(stroke)Stroke(output,style);Charge(data.Commands.Count*8L);AppendPath(output,data);
                    if(paint.AxialFill!=null||paint.RadialFill!=null)
                    {
                        var determinant=matrix.A*matrix.D-matrix.B*matrix.C;if(!double.IsFinite(determinant)||Math.Abs(determinant)<1e-12)throw new NotSupportedException("Axial paint requires a stable invertible object CTM.");
                        if(fill)
                        {
                            // Keep the path clip local to this shading, so its solid stroke is independent.
                            output.AppendLine("n q");AppendPath(output,data);output.AppendLine(evenOdd?"W* n":"W n");output.AppendLine($"/{(paint.AxialFill is{}axial?Shading(axial):Shading(paint.RadialFill!))} sh Q");
                            if(stroke){AppendPath(output,data);output.AppendLine("S");}
                        }
                        else output.AppendLine(stroke?"S":"n");
                    }
                    else output.AppendLine(fill?stroke?(evenOdd?"B*":"B"):(evenOdd?"f*":"f"):stroke?"S":"n");break;
                case "TextObject":
                    var textStroke=Bool(xml,"Stroke",false);var textFill=Bool(xml,"Fill",true);
                    var run=fonts.Layout(source.Resources,xml);
                    if(embedTrueTypeFonts && !textStroke && textFill && run.CharDirection==0 && run.ReadDirection==0 && !run.Font.IsCff && run.Font.CanEmbedOutlines && run.Glyphs.Count>0)
                    {
                        if(!embeddedTtfFonts.TryGetValue(run.Font,out var ttfEntry))
                        {
                            var rawFontBytes=source.Resources.ReadFontData(OfdId.Parse(xml.RequireAttribute("Font")));
                            ttfEntry=new TtfEmbedEntry("TT"+(embeddedTtfFonts.Count+1),file.Reserve(),run.Font,rawFontBytes);
                            embeddedTtfFonts[run.Font]=ttfEntry;
                        }
                        var firstG=run.Glyphs[0];
                        output.AppendLine($"BT /{ttfEntry.Name} {N(run.Size)} Tf {N(run.HorizontalScale*100)} Tz");
                        output.AppendLine($"1 0 0 -1 {N(firstG.X)} {N(firstG.Y)} Tm");
                        var hexBuf=new StringBuilder();
                        foreach(var g in run.Glyphs)
                        {
                            ttfEntry.UsedGids[g.Id]=g.Text;
                            hexBuf.Append(g.Id.ToString("X4",System.Globalization.CultureInfo.InvariantCulture));
                        }
                        output.AppendLine($"<{hexBuf}> Tj ET Q");
                        break;
                    }
                    var sourceGlyphDots=textStroke&&roundDots==PdfRoundDotMode.SourceCircles&&style.DashPattern.Any(v=>v==0);
                    if(sourceGlyphDots)RequireSourceDotPen(style);
                    if(textStroke){if(style.LineWidth<=0)throw new NotSupportedException("Text outline strokes require a positive millimetre pen width.");Stroke(output,style,sourceGlyphDots);}
                    var prefix=output.ToString(prefixStart,output.Length-prefixStart);Charge(prefix.Length);textLayer.Append(prefix);
                    // Preserve visible z-order; queue the original invisible text objects in
                    // source order after all page graphics. Interleaved Form Do calls otherwise
                    // make some extractors insert spurious line breaks between inline styles.
                    foreach(var glyph in run.Glyphs)
                    {
                        Charge(1);
                        var scale=run.Size/run.Font.UnitsPerEm;var glyphMatrix=TextOrientation.GlyphMatrix(run.CharDirection,scale,run.HorizontalScale,new(glyph.X,glyph.Y));
                        if(textStroke)
                        {
                            var outline=fonts.Outline(run.Font,glyph.Id);if(outline.Commands.Count==0)continue;
                            var glyphData=new PathData(outline.Commands.Select(c=>new PathCommand(c.Operator.ToString(),c.Values.ToArray())));Charge(glyphData.Commands.Count*(textFill?16L:8L));
                            if(sourceGlyphDots)
                            {
                                var placed=new PathData(glyphData.Commands.Select(c=>new PathCommand(c.Operator,c.Operands.Chunk(2).SelectMany(v=>{var p=glyphMatrix.Transform(new(v[0],v[1]));return new[]{p.X,p.Y};}).ToArray())));
                                // Isolate dot Stroke color/ca; a subsequent glyph fill
                                // retains its own original fill color and opacity.
                                output.AppendLine("q");SourceDotStroke(output,placed,style,strokeAlpha);output.AppendLine("Q");
                            }
                            else{AppendPath(output,glyphData,glyphMatrix);output.AppendLine("S");}
                            if(textFill){AppendPath(output,glyphData,glyphMatrix);output.AppendLine("f");}
                        }
                        else if(textFill&&fonts.OutlineForm(run.Font,glyph,fillAlpha==OpacityMath.ProductScale)is{}form)output.AppendLine($"q {Matrix(glyphMatrix)} cm /{form} Do Q");
                    }
                    // Both paint flags may be disabled: retain source text in the existing 3 Tr
                    // layer without invoking a visible glyph Form. This is not redaction.
                    var tokens=new StringBuilder();string? currentFont=null;double cursor=0,baseline=0;var initialized=false;var openRun=false;
                    void Flush()
                    {
                        if(!openRun)return;textLayer.Append(tokens).AppendLine("] TJ");tokens.Clear();openRun=false;
                    }
                    var reading=PdfFonts.ReadingFrame(run);
                    if(reading==0)
                    {
                    textLayer.AppendLine($"BT 3 Tr {N(run.HorizontalScale*100)} Tz");
                    foreach(var glyph in run.Glyphs)
                    {
                        if(glyph.Text.Length==0)continue;
                        var encoded=fonts.RegisterOriented(run.Font,glyph,run.CharDirection,run.HorizontalScale);
                        if(currentFont!=encoded.Font||!initialized||baseline!=glyph.Y)
                        {
                            Flush();
                            if(currentFont!=encoded.Font)textLayer.AppendLine($"/{encoded.Font} {N(run.Size)} Tf");
                            if(!initialized||baseline!=glyph.Y){textLayer.AppendLine($"1 0 0 -1 {N(glyph.X)} {N(glyph.Y)} Tm");cursor=glyph.X;}
                            currentFont=encoded.Font;baseline=glyph.Y;initialized=true;
                        }
                        if(!openRun){textLayer.Append('[');openRun=true;}
                        var adjustment=(cursor-glyph.X)*1000/(run.Size*run.HorizontalScale);if(Math.Abs(adjustment)>1e-10)tokens.Append(N(adjustment)).Append(' ');
                        tokens.Append($"<{encoded.Code:X2}> ");cursor=glyph.X+(glyph.SearchWidth??run.Font.GetGlyphMetrics(glyph.Id).AdvanceWidth)*(run.Size/run.Font.UnitsPerEm)*run.HorizontalScale;
                    }
                    }
                    else
                    {
                        var frame=TextOrientation.GlyphMatrix(reading,1,1,new(0,0));var origin=run.Glyphs[0];
                        textLayer.AppendLine("BT 3 Tr 100 Tz");
                        textLayer.AppendLine($"{N(frame.A)} {N(frame.B)} {N(frame.C)} {N(frame.D)} {N(origin.X)} {N(origin.Y)} Tm");cursor=0;
                        foreach(var glyph in run.Glyphs)
                        {
                            if(glyph.Text.Length==0)continue;
                            var encoded=fonts.RegisterReading(run.Font,glyph,reading,run.CharDirection,run.HorizontalScale);
                            if(currentFont!=encoded.Font){Flush();textLayer.AppendLine($"/{encoded.Font} {N(run.Size)} Tf");currentFont=encoded.Font;}
                            if(!openRun){textLayer.Append('[');openRun=true;}
                            var along=reading==90?glyph.Y-origin.Y:reading==270?origin.Y-glyph.Y:origin.X-glyph.X;
                            var adjustment=(cursor-along)*1000/run.Size;if(Math.Abs(adjustment)>1e-10)tokens.Append(N(adjustment)).Append(' ');
                            tokens.Append($"<{encoded.Code:X2}> ");cursor=along+run.Font.GetGlyphMetrics(glyph.Id).AdvanceWidth*(run.Size/run.Font.UnitsPerEm);
                        }
                    }
                    Flush();textLayer.AppendLine("0 Tr ET Q");
                    break;
                case "ImageObject":
                    var image=graphic.ImageMask is{}imageMask?MaskedImage(source.Resources,graphic.SelectImageResource(imageSources),imageMask):Image(source.Resources,graphic.SelectImageResource(imageSources),graphic.Style.Clips!=null&&fillAlpha<OpacityMath.ProductScale);output.AppendLine($"1 0 0 -1 0 1 cm /{image} Do");break;
            }
            output.AppendLine("Q");
        }
        private string Shading(ResolvedAxialShading axial)
        {
            if(shadings.TryGetValue(axial,out var found))return found.Name;
            if(shadings.Count==4096)throw new InvalidDataException("PDF axial paint count exceeds4096.");Charge(32);
            var function=PaintFunction(axial.First,axial.Last,axial.Ramp);
            var name="Sh"+(shadings.Count+1);var id=file.Add($"<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [{N(axial.Start.X)} {N(axial.Start.Y)} {N(axial.End.X)} {N(axial.End.Y)}] /Domain [0 1] /Function {function} 0 R /Extend [{((axial.Extend&1)!=0?"true":"false")} {((axial.Extend&2)!=0?"true":"false")}] >>");shadings.Add(axial,(name,id));return name;
        }
        private string Shading(ResolvedRadialShading radial)
        {
            if(shadings.TryGetValue(radial,out var found))return found.Name;
            if(shadings.Count==4096)throw new InvalidDataException("PDF gradient paint count exceeds4096.");Charge(32);
            var function=PaintFunction(radial.First,radial.Last,radial.Ramp);
            var name="Sh"+(shadings.Count+1);var id=file.Add($"<< /ShadingType 3 /ColorSpace /DeviceRGB /Coords [{N(radial.Center.X)} {N(radial.Center.Y)} {N(radial.StartRadius)} {N(radial.Center.X)} {N(radial.Center.Y)} {N(radial.EndRadius)}] /Domain [0 1] /Function {function} 0 R /Extend [{((radial.Extend&1)!=0?"true":"false")} {((radial.Extend&2)!=0?"true":"false")}] >>");shadings.Add(radial,(name,id));return name;
        }
        private string Pattern(ResolvedTilingPattern pattern,AffineMatrix matrix,Box boundary)
        {
            matrix=pattern.Definition.Transform==AffineMatrix.Identity?matrix:pattern.Definition.Transform.Then(matrix);
            var det=matrix.A*matrix.D-matrix.B*matrix.C;if(!double.IsFinite(det)||Math.Abs(det)<1e-12)throw new NotSupportedException("Pattern requires stable invertible object CTM.");
            Point Inverse(double x,double y){x-=matrix.E;y-=matrix.F;return new((matrix.D*x-matrix.C*y)/det,(-matrix.B*x+matrix.A*y)/det);}
            var points=new[]{Inverse(boundary.X,boundary.Y),Inverse(boundary.X+boundary.Width,boundary.Y),Inverse(boundary.X,boundary.Y+boundary.Height),Inverse(boundary.X+boundary.Width,boundary.Y+boundary.Height)};
            if(points.Any(p=>Math.Abs(p.X)>1e6||Math.Abs(p.Y)>1e6))throw new NotSupportedException("Pattern local coordinate precision limit exceeded.");
            var p=pattern.Definition;var nx=Math.Ceiling((points.Max(v=>v.X)-points.Min(v=>v.X))/p.XStep)+2;var ny=Math.Ceiling((points.Max(v=>v.Y)-points.Min(v=>v.Y))/p.YStep)+2;
            if(!double.IsFinite(nx)||!double.IsFinite(ny)||nx>1000000||ny>1000000||nx*ny>1000000-patternCells)throw new InvalidDataException("PDF aggregate conservative pattern-cell work exceeds1000000.");patternCells+=(long)(nx*ny);Charge((long)(nx*ny));
            // Pattern Matrix maps to the content stream's INITIAL PDF user frame, not its current CTM.
            var page=new AffineMatrix(PointsPerMm,0,0,-PointsPerMm,-currentPageBox.X*PointsPerMm,(currentPageBox.Y+currentPageBox.Height)*PointsPerMm);var pdf=matrix.Then(page);var key=(pattern,pdf);
            if(patterns.TryGetValue(key,out var cached))return cached.Name;if(patterns.Count==4096)throw new InvalidDataException("PDF pattern count exceeds4096.");
            var content=new StringBuilder(Color(pattern.Ink)+" rg\n");AppendPath(content,p.Polygon);content.AppendLine(p.EvenOdd?"f*":"f");Charge(content.Length+p.Edges);
            var name="Pat"+(patterns.Count+1);var id=file.Stream($"/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 {N(p.Width)} {N(p.Height)}] /XStep {N(p.XStep)} /YStep {N(p.YStep)} /Matrix [{Matrix(pdf)}] /Resources << >>",content.ToString());patterns.Add(key,(name,id));return name;
        }
        private int PaintFunction(Rgba first,Rgba last,ResolvedColorRamp? ramp)
        {
            int Linear(Rgba a,Rgba b)=>file.Add($"<< /FunctionType 2 /Domain [0 1] /C0 [{Color(a)}] /C1 [{Color(b)}] /N 1 >>");
            if(ramp==null)return Linear(first,last);
            if(first!=ramp.Stops[0].Color||last!=ramp.Stops[^1].Color)throw new InvalidDataException("Resolved gradient endpoints do not match its ramp.");
            Charge(ramp.Stops.Count*8);var functions=new List<int>();
            for(var i=1;i<ramp.Stops.Count;i++)functions.Add(Linear(ramp.Stops[i-1].Color,ramp.Stops[i].Color));
            return file.Add($"<< /FunctionType 3 /Domain [0 1] /Functions [{string.Join(' ',functions.Select(id=>$"{id} 0 R"))}] /Bounds [{string.Join(' ',ramp.Stops.Skip(1).SkipLast(1).Select(s=>N(s.Position)))}] /Encode [{string.Join(' ',functions.Select(_=>"0 1"))}] >>");
        }
        private void ValidateParameters(ResourceCatalog resources,OfdId id)
        {
            Charge(1);resources.ValidateDrawingParameters(id);
        }
        private static bool Rule(XElement xml)=>((string?)xml.Attribute("Rule")??"NonZero")switch{"NonZero"=>false,"Even-Odd"=>true,_=>throw new InvalidDataException("Unknown PDF source fill rule.")};
        private void Stroke(StringBuilder output,ResolvedGraphicStyle style,bool sourceCircles=false)
        {
            if(roundDots==PdfRoundDotMode.SourceCircles&&!sourceCircles&&style.DashPattern.Any(v=>v==0))throw new NotSupportedException("Source circle dots do not support zero-dashed clip pens.");
            if(style.DashPattern.Count>256)throw new InvalidDataException("PDF dash count limit exceeded.");
            Charge(style.DashPattern.Count+1);
            // Spell out an odd array's full alternating cycle. This is equivalent PDF
            // semantics and avoids backend differences for odd arrays/negative phase.
            var pattern=style.DashPattern.ToArray();
            if(pattern.Any(v=>!double.IsFinite(v)||v<0)||!double.IsFinite(style.DashOffset))throw new InvalidDataException("Invalid PDF dash pattern/phase.");
            if(pattern.Length%2!=0)pattern=pattern.Concat(pattern).ToArray();
            var phase=0d;
            if(pattern.Length!=0)
            {
                var period=pattern.Sum();if(!double.IsFinite(period)||period<=0)throw new InvalidDataException("Invalid PDF dash period.");
                phase=style.DashOffset%period;if(phase<0)phase+=period;if(phase==period)phase=0;
            }
            if(style.Join.Equals("Miter",StringComparison.OrdinalIgnoreCase)&&style.MiterLimit<1)throw new NotSupportedException("PDF miter joins require MiterLimit >= 1.");
            var cap=style.Cap.ToLowerInvariant()switch{"butt"=>0,"round"=>1,"square"=>2,_=>throw new InvalidDataException("Unknown cap.")};var join=style.Join.ToLowerInvariant()switch{"miter"=>0,"round"=>1,"bevel"=>2,_=>throw new InvalidDataException("Unknown join.")};
            output.AppendLine($"{N(style.LineWidth)} w {cap} J {join} j {N(Math.Max(1,style.MiterLimit))} M [{string.Join(' ',pattern.Select(N))}] {N(phase)} d");
        }
        private static void RequireSourceDotPen(ResolvedGraphicStyle style)
        {
            if(!style.Cap.Equals("Round",StringComparison.OrdinalIgnoreCase)||style.DashPattern.Count!=2||style.DashPattern[0]!=0||style.DashPattern[1]<=0)throw new NotSupportedException("Source circle dots require Round cap and exactly[0,positive gap].");
        }
        private void SourceDotStroke(StringBuilder output,PathData path,ResolvedGraphicStyle style,int opacity)
        {
            RequireSourceDotPen(style);
            Stroke(output,style,true);Charge(path.Commands.Count*8L);
            if(!double.IsFinite(style.LineWidth)||style.LineWidth<=0||style.LineWidth>1e9)throw new NotSupportedException("Source circle dots require a positive bounded pen width.");
            var gap=style.DashPattern[1];var phase=style.DashOffset%gap;if(phase<0)phase+=gap;if(phase==gap)phase=0;var first=phase==0?0:gap-phase;
            if(phase!=0&&(first<=0||first>=gap)||phase==0&&style.DashOffset!=0&&Math.Abs(style.DashOffset)<gap)throw new InvalidDataException("Source dot phase cannot be represented distinctly.");
            var radius=style.LineWidth/2;if(radius==0)throw new InvalidDataException("Source circle radius underflow.");
            var centers=new List<Point>();List<Point>? points=null;var closed=false;var pointCount=0;
            void Validate(Point p)
            {if(!double.IsFinite(p.X)||!double.IsFinite(p.Y)||Math.Abs(p.X)>1e9||Math.Abs(p.Y)>1e9)throw new InvalidDataException("Source dot coordinate limit exceeded.");}
            void Add(Point p)
            {
                Charge(1);if(++pointCount>32768)throw new InvalidDataException("Source dot polyline point limit32768 exceeded.");
                Validate(p);
                if(points!.Count==0||points[^1]!=p)points.Add(p);
            }
            static Point Mid(Point a,Point b)=>new((a.X+b.X)/2,(a.Y+b.Y)/2);
            static double Distance(Point p,Point a,Point b)
            {
                var dx=b.X-a.X;var dy=b.Y-a.Y;var length=dx*dx+dy*dy;if(length==0)return Math.Sqrt(Math.Pow(p.X-a.X,2)+Math.Pow(p.Y-a.Y,2));
                var t=Math.Clamp(((p.X-a.X)*dx+(p.Y-a.Y)*dy)/length,0,1);return Math.Sqrt(Math.Pow(p.X-(a.X+t*dx),2)+Math.Pow(p.Y-(a.Y+t*dy),2));
            }
            void Curve(Point a,Point b,Point c,Point d,int depth)
            {
                Charge(1);if(depth>16)throw new InvalidDataException("Source dot curve depth16 exceeded.");
                if(Math.Max(Distance(b,a,d),Distance(c,a,d))<=roundDotFlatness!.Value){Add(d);return;}
                var ab=Mid(a,b);var bc=Mid(b,c);var cd=Mid(c,d);var x=Mid(ab,bc);var y=Mid(bc,cd);var m=Mid(x,y);Curve(a,ab,x,m,depth+1);Curve(m,y,cd,d,depth+1);
            }
            void Finish()
            {
                if(points==null)return;if(points.Count<2)throw new NotSupportedException("Source dot zero-length subpaths are unsupported.");var remaining=first;
                for(var i=0;i<points.Count-1;i++)
                {
                    Charge(1);var a=points[i];var b=points[i+1];var dx=b.X-a.X;var dy=b.Y-a.Y;var length=Math.Sqrt(dx*dx+dy*dy);var at=0d;Point? previous=null;
                    if(!double.IsFinite(length)||length<=0)throw new InvalidDataException("Source dot segment did not advance.");
                    while(remaining<length-at)
                    {
                        Charge(1);if(centers.Count>=16384)throw new InvalidDataException("Source dot candidate limit16384 exceeded.");var next=at+remaining;
                        if(next>=length||remaining>0&&next<=at)throw new InvalidDataException("Source dot subdivision did not advance distinctly.");var p=next==0?a:new Point(a.X+dx*(next/length),a.Y+dy*(next/length));
                        if(previous==p)throw new InvalidDataException("Source dot centers did not advance distinctly.");centers.Add(p);previous=p;at=next;remaining=gap;
                    }
                    var tail=length-at;var reduced=remaining-tail;if(tail>0&&reduced>=remaining)throw new InvalidDataException("Source dot cross-segment distance did not decrease distinctly.");remaining=reduced;
                }
            }
            foreach(var command in path.Commands)
            {
                Charge(1);var v=command.Operands;
                switch(command.Operator)
                {
                    case "M":case "S":Finish();points=[];closed=false;Add(new(v[0],v[1]));break;
                    case "L":if(points==null||closed)throw new NotSupportedException("Source dot polylines require a moveto after close.");Add(new(v[0],v[1]));break;
                    case "Q":case "B":
                        if(roundDotFlatness==null)throw new NotSupportedException("Source dot curves require explicit RoundDotFlatnessMm; strict mode remains polyline only.");
                        if(points==null||closed)throw new NotSupportedException("Source dot curve requires an open subpath.");
                        var controls=v.Chunk(2).Select(p=>new Point(p[0],p[1])).ToArray();foreach(var p in controls)Validate(p);var a=points[^1];
                        if(command.Operator=="B")Curve(a,controls[0],controls[1],controls[2],0);
                        else{var b=new Point(a.X+(controls[0].X-a.X)*2/3,a.Y+(controls[0].Y-a.Y)*2/3);var c=new Point(controls[1].X+(controls[0].X-controls[1].X)*2/3,controls[1].Y+(controls[0].Y-controls[1].Y)*2/3);Curve(a,b,c,controls[1],0);}break;
                    case "C":if(points==null||closed)throw new NotSupportedException("Source dot close requires one open subpath.");Add(points[0]);closed=true;break;
                    default:throw new NotSupportedException("Source circle dots support moveto line close and explicit flattened Q/B curves; elliptical arcs remain unsupported.");
                }
            }
            Finish();
            if(!alphas.TryGetValue((opacity,opacity),out var alpha)){Charge(1);alpha=("GS"+(alphas.Count+1),file.Add($"<< /Type /ExtGState /ca {N(OpacityMath.Normalize(opacity))} /CA {N(OpacityMath.Normalize(opacity))} >>"));alphas.Add((opacity,opacity),alpha);}
            output.AppendLine($"/{alpha.Name} gs {Color(style.Stroke)} rg");var k=4*(Math.Sqrt(2)-1)/3*radius;
            foreach(var p in centers)
            {
                Charge(32);var x=p.X;var y=p.Y;
                output.AppendLine($"{N(x+radius)} {N(y)} m");
                output.AppendLine($"{N(x+radius)} {N(y+k)} {N(x+k)} {N(y+radius)} {N(x)} {N(y+radius)} c");
                output.AppendLine($"{N(x-k)} {N(y+radius)} {N(x-radius)} {N(y+k)} {N(x-radius)} {N(y)} c");
                output.AppendLine($"{N(x-radius)} {N(y-k)} {N(x-k)} {N(y-radius)} {N(x)} {N(y-radius)} c");
                output.AppendLine($"{N(x+k)} {N(y-radius)} {N(x+radius)} {N(y-k)} {N(x+radius)} {N(y)} c h");
                if(output.Length>16*1024*1024)throw new InvalidDataException("PDF content length limit exceeded.");
            }
            // One nonzero compound fill unions all circles before applying alpha.
            output.AppendLine("f");
        }
        // Only an exact, nondegenerate, single-contour rectangle is a proof witness.
        // No epsilon, curve/stroke bounds or union-of-Area bounding-box inference.
        private static Box? SimpleRectangle(PathData path,AffineMatrix matrix)
        {
            var c=path.Commands;
            if(c.Count!=5||c[0].Operator is not("M"or"S")||c[4].Operator!="C"||c[4].Operands.Count!=0||
                c.Take(4).Any(v=>v.Operands.Count!=2)||c.Skip(1).Take(3).Any(v=>v.Operator!="L"))return null;
            // Restrict the witness to exact integer arithmetic: each product is
            // <=1e12 and each sum <=2e12+1e6, below the53-bit integer limit.
            // Other finite coordinates/matrices remain supported through the old mask.
            static bool Integral(double v)=>double.IsFinite(v)&&Math.Abs(v)<=1e6&&v==Math.Truncate(v);
            if(new[]{matrix.A,matrix.B,matrix.C,matrix.D,matrix.E,matrix.F}.Any(v=>!Integral(v))||
                c.Take(4).SelectMany(v=>v.Operands).Any(v=>!Integral(v)))return null;
            var points=c.Take(4).Select(v=>matrix.Transform(new(v.Operands[0],v.Operands[1]))).ToArray();
            if(points.Any(p=>!double.IsFinite(p.X)||!double.IsFinite(p.Y)||Math.Abs(p.X)>1e9||Math.Abs(p.Y)>1e9)||points.Distinct().Count()!=4)return null;
            var x0=points.Min(p=>p.X);var x1=points.Max(p=>p.X);var y0=points.Min(p=>p.Y);var y1=points.Max(p=>p.Y);
            if(x0>=x1||y0>=y1||points.Any(p=>(p.X!=x0&&p.X!=x1)||(p.Y!=y0&&p.Y!=y1)))return null;
            for(var i=0;i<4;i++){var a=points[i];var b=points[(i+1)%4];if(a.X!=b.X&&a.Y!=b.Y)return null;}
            return new(x0,y0,x1-x0,y1-y0);
        }
        private static bool ProofContains(Box outer,Box inner)
        {
            // All endpoints/differences are exact bounded integers; do not round
            // fractional bounds outward to manufacture a containment witness.
            var values=new[]{outer.X,outer.Y,outer.Width,outer.Height,inner.X,inner.Y,inner.Width,inner.Height};
            if(values.Any(v=>!double.IsFinite(v)||Math.Abs(v)>2e9||v!=Math.Truncate(v))||outer.Width<=0||outer.Height<=0||inner.Width<=0||inner.Height<=0)return false;
            return outer.X<=inner.X&&outer.Y<=inner.Y&&outer.X+outer.Width>=inner.X+inner.Width&&outer.Y+outer.Height>=inner.Y+inner.Height;
        }
        private void Clip(StringBuilder output,ResourceCatalog resources,ClipSet? set,Box boundary,AffineMatrix? transform,Box? rectangularInk=null)
        {
            if(set==null)return;var root=set.ToXml();Check(root,"TransFlag","Clip");if(root.Elements().Count()>128)throw new InvalidDataException("PDF clip count limit exceeded.");
            var forms=new List<int>();var redundant=rectangularInk!=null;
            foreach(var clip in root.Elements())
            {
                Check(clip,"","Area");var areas=clip.Elements().ToArray();if(areas.Length==0||areas.Length>128)throw new InvalidDataException("PDF Clip Area count is outside1..128.");
                var content=new StringBuilder("1 g 1 G\n");
                var covered=false;var simple=true;
                foreach(var area in areas)
                {
                    Check(area,"CTM DrawParam","Path Text");var items=area.Elements().ToArray();if(items.Length!=1)throw new InvalidDataException("PDF clip Area needs one Path or Text.");var item=items[0];
                    var matrix=item.Attribute("CTM")is{}pm?AffineMatrix.Parse(pm.Value):AffineMatrix.Identity;if(area.Attribute("CTM")is{}am)matrix=matrix.Then(AffineMatrix.Parse(am.Value));if(set.TransformWithObject)matrix=matrix.Then(transform??AffineMatrix.Identity);matrix=matrix.Then(new(1,0,0,1,boundary.X,boundary.Y));
                    XElement? parameters=null;if(area.Attribute("DrawParam")is{}dp){var penId=OfdId.Parse(dp.Value);ValidateParameters(resources,penId);parameters=resources.ResolveDrawingParameters(penId);}
                    var collapsed=matrix.A*matrix.D-matrix.B*matrix.C==0; // Still validate the complete Area before discarding collapsed paint.
                    var areaContent=new StringBuilder();var style=ClipStroke(item,parameters);areaContent.AppendLine($"q {N(matrix.A)} {N(matrix.B)} {N(matrix.C)} {N(matrix.D)} {N(matrix.E)} {N(matrix.F)} cm");
                    // Stroke in area coordinates; PDF's CTM transforms its geometry as well as its centerline.
                    // Glyph size/HScale is already applied to outlines, but never to the millimetre pen width.
                    Stroke(areaContent,style);
                    if(item.Name==OfdXml.Namespace+"Path")
                    {
                        Check(item,"Stroke Fill Rule CTM LineWidth Cap Join DashOffset DashPattern MiterLimit","AbbreviatedData");
                        if(item.Elements(OfdXml.Namespace+"AbbreviatedData").Count()!=1)throw new InvalidDataException("PDF clip Path requires one AbbreviatedData.");
                        Check(item.Element(OfdXml.Namespace+"AbbreviatedData")!,"","");
                        var data=PathData.Parse(item.RequiredText("AbbreviatedData"));Charge(data.Commands.Count*8L);AppendPath(areaContent,data,AffineMatrix.Identity);PaintClip(areaContent,Bool(item,"Stroke",true),Bool(item,"Fill",false),Rule(item));
                        if(rectangularInk is{}ink)
                        {
                            Charge(128);
                            var rectangle=!collapsed&&Bool(item,"Fill",false)&&!Bool(item,"Stroke",true)?SimpleRectangle(data,matrix):null;
                            if(rectangle is{}r)covered|=ProofContains(r,ink);
                            else simple=false;
                        }
                    }
                    else
                    {
                        simple=false;
                        Check(item,"Font Size HScale CharDirection ReadDirection Weight Italic CTM Fill Stroke LineWidth Cap Join DashOffset DashPattern MiterLimit","TextCode CGTransform");
                        var run=fonts.Layout(resources,item);foreach(var glyph in run.Glyphs)
                        {
                            var outline=fonts.Outline(run.Font,glyph.Id);if(outline.Commands.Count==0)continue;var scale=run.Size/run.Font.UnitsPerEm;
                            var glyphMatrix=TextOrientation.GlyphMatrix(run.CharDirection,scale,run.HorizontalScale,new(glyph.X,glyph.Y));
                            var data=new PathData(outline.Commands.Select(c=>new PathCommand(c.Operator.ToString(),c.Values.ToArray())));Charge(data.Commands.Count*8L);AppendPath(areaContent,data,glyphMatrix);PaintClip(areaContent,Bool(item,"Stroke",false),Bool(item,"Fill",true),false);
                        }
                    }
                    areaContent.AppendLine("Q");
                    const int clipContentLimit=16*1024*1024;
                    if(areaContent.Length>clipContentLimit||!collapsed&&areaContent.Length>clipContentLimit-content.Length)
                        throw new InvalidDataException("PDF clip content length limit exceeded.");
                    Charge(areaContent.Length); // New temporary-buffer copy/discard work, before appending.
                    if(collapsed)simple=false;else content.Append(areaContent);
                }
                redundant&=simple&&covered;
                Charge(content.Length);forms.Add(MaskForm(content.ToString(),""));
            }
            if(forms.Count==0)return;
            var combined=forms[0];
            foreach(var next in forms.Skip(1))
            {
                var state=file.Add($"<< /Type /ExtGState /SMask << /S /Alpha /G {next} 0 R >> >>");
                combined=MaskForm("/Next gs /Previous Do\n",$"/ExtGState << /Next {state} 0 R >> /XObject << /Previous {combined} 0 R >>");
            }
            var name="Clip"+(clipStates.Count+1);var id=file.Add($"<< /Type /ExtGState /SMask << /S /Alpha /G {combined} 0 R >> >>");clipStates.Add((name,id));
            // Retain the validated mask objects/resources and their original ordering.
            // Suppress only its use after EVERY Clip proved containment. Geometric
            // intersection is idempotent; multiplying two separately rasterized edge
            // coverages is not. This does not introduce a replacement hard clip.
            if(!redundant)output.AppendLine($"/{name} gs");
        }
        private static void PaintClip(StringBuilder output,bool stroke,bool fill,bool evenOdd)
        {
            if(stroke&&fill)output.AppendLine(evenOdd?"B*":"B");else if(stroke)output.AppendLine("S");else if(fill)output.AppendLine(evenOdd?"f*":"f");else output.AppendLine("n");
        }
        private static ResolvedGraphicStyle ClipStroke(XElement shape,XElement? parameters)
        {
            string? A(string name)=>(string?)shape.Attribute(name)??(string?)parameters?.Attribute(name);
            double Number(string name,double fallback)=>A(name)is{}v?OfdXml.ParseNumber(v):fallback;
            var width=Number("LineWidth",.353);var miter=Number("MiterLimit",3.528);var offset=Number("DashOffset",0);
            var dash=A("DashPattern")?.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).Select(OfdXml.ParseNumber).ToArray()??[];
            if(width<0||miter<0||dash.Any(v=>v<0)||dash.Length>0&&dash.All(v=>v==0))throw new InvalidDataException("Invalid PDF clip stroke parameters.");
            return new(width,A("Join")??"Miter",A("Cap")??"Butt",offset,Array.AsReadOnly(dash),miter,new(255,255,255),new(255,255,255),true,255);
        }
        private int MaskForm(string content,string resources)
        {
            var b=currentPageBox;return file.Stream($"/Type /XObject /Subtype /Form /FormType 1 /BBox [{N(b.X)} {N(b.Y)} {N(b.X+b.Width)} {N(b.Y+b.Height)}] /Group << /S /Transparency /CS /DeviceGray /I true /K false >> /Resources << {resources} >>",content);
        }
        private string MaskedImage(ResourceCatalog resources,OfdId id,OfdId mask)
        {
            var media=resources.GetMedia(id);var mm=resources.GetMedia(mask);
            if(!media.Type.Equals("Image",StringComparison.OrdinalIgnoreCase)||!mm.Type.Equals("Image",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("PDF ImageMask requires two image resources.");
            var format=Ofdrw.Imaging.EncodedImageFormat.Normalize(media.Format);var mf=Ofdrw.Imaging.EncodedImageFormat.Normalize(mm.Format);Ofdrw.Imaging.EncodedImageFormat.Validate(mf,"PNG");
            var key=(resources.Get(id).DataPath??throw new InvalidDataException("PDF masked image has no data."),resources.Get(mask).DataPath??throw new InvalidDataException("PDF ImageMask has no data."));
            if(maskedImages.TryGetValue(key,out var old)){Ofdrw.Imaging.EncodedImageFormat.Validate(format,old.Format);return old.Name;}
            if(maskedImages.Count>=256)throw new InvalidDataException("PDF masked-image pair limit exceeded.");
            var remaining=(int)Math.Min(4*1024*1024,(16*1024*1024-imagePixels)/3);if(remaining<=0)throw new InvalidDataException("PDF masked-image pixel budget exhausted.");
            var sourceLength=reader.GetPartLength(key.Item1);var maskLength=reader.GetPartLength(key.Item2);
            if(sourceLength>16*1024*1024||maskLength>16*1024*1024)throw new InvalidDataException("PDF ImageMask encoded part limit exceeded before read.");
            if(8*(sourceLength+maskLength)>128*1024*1024-work)throw new InvalidDataException("PDF ImageMask input work exceeded before read.");
            var value=Ofdrw.Imaging.BinaryImageMaskDecoder.Decode(reader.ReadPart(key.Item1,16*1024*1024),reader.ReadPart(key.Item2,16*1024*1024),new(MaxPixels:remaining,MaxWork:128*1024*1024-work));
            Ofdrw.Imaging.EncodedImageFormat.Validate(format,value.SourceFormat);Charge(value.WorkUnits);imagePixels+=value.DecodedPixels;var png=value.Image;var count=png.Width*png.Height;
            var rgb=new byte[count*3];var alpha=new byte[count];for(var i=0;i<count;i++){png.Rgba.AsSpan(i*4,3).CopyTo(rgb.AsSpan(i*3));alpha[i]=png.Rgba[i*4+3];}
            var soft=file.Stream($"/Type /XObject /Subtype /Image /Width {png.Width} /Height {png.Height} /ColorSpace /DeviceGray /BitsPerComponent 8",alpha);
            var image=file.Stream($"/Type /XObject /Subtype /Image /Width {png.Width} /Height {png.Height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /SMask {soft} 0 R",rgb);
            var name="ImMask"+(maskedImages.Count+1);maskedImages.Add(key,(name,IsolatedImage(image),value.SourceFormat));return name;
        }
        private string Image(ResourceCatalog resources,OfdId id,bool isolate)
        {
            var media=resources.GetMedia(id);if(!string.Equals(media.Type,"Image",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("PDF resource is not an image.");var path=resources.Get(id).DataPath??throw new InvalidDataException("PDF image has no data.");
            var format=Ofdrw.Imaging.EncodedImageFormat.Normalize(media.Format);
            if(images.TryGetValue(path,out var cached))
            {
                Ofdrw.Imaging.EncodedImageFormat.Validate(format,cached.Format);
                return ImageName(path,cached,isolate);
            }
            var bytes=resources.ReadImageData(id);Charge(bytes.Length*8L);int objectId;var isolated=false;
            var actual=Ofdrw.Imaging.EncodedImageFormat.Detect(bytes);Ofdrw.Imaging.EncodedImageFormat.Validate(format,actual);
            if(actual is "PNG" or "BMP" or "GIF" or "TIFF" or "JP2" or "J2K" or "JB2")
            {
                PngImage png;
                if(actual=="BMP"){var decoded=Ofdrw.Imaging.BmpDecoder.Decode(bytes,new(MaxWork:128*1024*1024-work));Charge(decoded.WorkUnits);png=new(decoded.Width,decoded.Height,decoded.Rgba);}
                else if(actual=="GIF"){var decoded=Ofdrw.Imaging.GifDecoder.Decode(bytes,new(MaxWork:128*1024*1024-work));Charge(decoded.WorkUnits);png=new(decoded.Width,decoded.Height,decoded.Rgba);}
                else if(actual=="TIFF"){var decoded=Ofdrw.Imaging.TiffDecoder.Decode(bytes,new(MaxWork:128*1024*1024-work));Charge(decoded.WorkUnits);png=new(decoded.Width,decoded.Height,decoded.Rgba);}
                else if(actual is "JP2" or "J2K"){var decoded=Ofdrw.Imaging.Jpeg2000Decoder.Decode(bytes,new(MaxWork:128*1024*1024-work));Charge(decoded.WorkUnits);png=new(decoded.Width,decoded.Height,decoded.Rgba);}
                else if(actual=="JB2"){var decoded=Ofdrw.Imaging.Jbig2Decoder.Decode(bytes,new(MaxWork:128*1024*1024-work));Charge(decoded.WorkUnits);png=new(decoded.Width,decoded.Height,decoded.Rgba);}
                else png=PngImage.Decode(bytes);
                Charge(png.Rgba.Length);imagePixels+=(long)png.Width*png.Height;if(imagePixels>16*1024*1024)throw new InvalidDataException("PDF image pixel limit exceeded.");var rgb=new byte[png.Width*png.Height*3];var alpha=new byte[png.Width*png.Height];
                for(var i=0;i<alpha.Length;i++){png.Rgba.AsSpan(i*4,3).CopyTo(rgb.AsSpan(i*3));alpha[i]=png.Rgba[i*4+3];}
                var mask=alpha.Any(v=>v!=255)?file.Stream($"/Type /XObject /Subtype /Image /Width {png.Width} /Height {png.Height} /ColorSpace /DeviceGray /BitsPerComponent 8",alpha):0;
                objectId=file.Stream($"/Type /XObject /Subtype /Image /Width {png.Width} /Height {png.Height} /ColorSpace /DeviceRGB /BitsPerComponent 8"+(mask==0?"":$" /SMask {mask} 0 R"),rgb);
                if(mask!=0)
                { objectId=IsolatedImage(objectId);isolated=true; }
            }
            else if(actual=="JPEG")
            {
                var decoded=Ofdrw.Imaging.JpegDecoder.Decode(bytes,new(MaxWork:128*1024*1024-work));Charge(decoded.WorkUnits);var jpeg=decoded.Info;imagePixels+=(long)jpeg.Width*jpeg.Height;if(imagePixels>16*1024*1024)throw new InvalidDataException("PDF image pixel limit exceeded.");
                if(jpeg.Profile==null)objectId=file.Stream($"/Type /XObject /Subtype /Image /Width {jpeg.Width} /Height {jpeg.Height} /ColorSpace /Device{(jpeg.Components==1?"Gray":"RGB")} /BitsPerComponent 8 /Filter /DCTDecode"+(jpeg.ColorTransform is{}ct?$" /DecodeParms << /ColorTransform {ct} >>":""),bytes,false);
                else
                {
                    var rgb=new byte[checked(jpeg.Width*jpeg.Height*3)];for(var i=0;i<jpeg.Width*jpeg.Height;i++)decoded.Rgba.AsSpan(i*4,3).CopyTo(rgb.AsSpan(i*3,3));Charge(rgb.Length);
                    objectId=file.Stream($"/Type /XObject /Subtype /Image /Width {jpeg.Width} /Height {jpeg.Height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Intent /RelativeColorimetric",rgb);
                }
            }
            else throw new NotSupportedException("PDF image format is unsupported; only selected PNG/JPEG/BMP/GIF are implemented.");
            var name="Im"+(images.Count+1);var image=(name,objectId,isolated,actual);images.Add(path,image);return ImageName(path,image,isolate);
        }
        private string ImageName(string path,(string Name,int Id,bool Isolated,string Format) image,bool isolate)
        {
            if(!isolate||image.Isolated)return image.Name;
            // An isolated group applies the object's constant alpha and clip mask
            // to the image as one composited result. Direct opaque image painting
            // loses constant alpha in Cairo when an external soft mask is active.
            // Cache this variant separately so mixed uses share one decoded asset.
            if(!isolatedImages.TryGetValue(path,out var group))
            { Charge(1);group=("ImGroup"+(isolatedImages.Count+1),IsolatedImage(image.Id));isolatedImages.Add(path,group); }
            return group.Name;
        }
        private string StampImageName(StampOverlayItem stamp)
        {
            if(stampImages.TryGetValue(stamp.SourceKey,out var cached))return cached.Name;
            var pxCount=checked(stamp.Width*stamp.Height);
            imagePixels+=pxCount;if(imagePixels>16*1024*1024)throw new InvalidDataException("PDF image pixel limit exceeded.");
            var rgb=new byte[pxCount*3];var alpha=new byte[pxCount];
            for(var i=0;i<pxCount;i++){stamp.Rgba.AsSpan(i*4,3).CopyTo(rgb.AsSpan(i*3));alpha[i]=stamp.Rgba[i*4+3];}
            var mask=alpha.Any(v=>v!=255)?file.Stream($"/Type /XObject /Subtype /Image /Width {stamp.Width} /Height {stamp.Height} /ColorSpace /DeviceGray /BitsPerComponent 8",alpha):0;
            var objId=file.Stream($"/Type /XObject /Subtype /Image /Width {stamp.Width} /Height {stamp.Height} /ColorSpace /DeviceRGB /BitsPerComponent 8"+(mask==0?"":$" /SMask {mask} 0 R"),rgb);
            var name="StampIm"+(stampImages.Count+1);
            stampImages[stamp.SourceKey]=(name,objId);
            return name;
        }
        private int IsolatedImage(int image)=>file.Stream($"/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 1 1] /Group << /S /Transparency /CS /DeviceRGB /I true /K false >> /Resources << /XObject << /RawImage {image} 0 R >> >>","/RawImage Do\n");
        private static string Matrix(AffineMatrix m)=>$"{N(m.A)} {N(m.B)} {N(m.C)} {N(m.D)} {N(m.E)} {N(m.F)}";
        private static string Color(Rgba c)=>$"{N(c.Red/255d)} {N(c.Green/255d)} {N(c.Blue/255d)}";
        private static string N(double value)=>PdfFile.Number(value);
    }
}
