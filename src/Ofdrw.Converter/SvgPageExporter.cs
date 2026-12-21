using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;
using StrokeGeometry = Ofdrw.Graphics.StrokeGeometry;
using Ofdrw.Imaging;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

namespace Ofdrw.Converter;

public sealed record SvgPageOptions(int DocumentIndex=0,double PixelsPerMillimeter=15,bool FlattenAnnotations=false,int MaxOutputBytes=16*1024*1024)
{
    public ImageSourceMode ImageSources {get;init;}=ImageSourceMode.RejectSubstitution;
    public TextAdvanceMode TextAdvances {get;init;}=TextAdvanceMode.DeclaredOffsets;
    /// <summary>Per-page processing allowance,1..64Mi work units; no CPU/RSS guarantee.</summary>
    public long MaxWork {get;init;}=64L*1024*1024;
    /// <summary>Explicitly discard validated document bookmarks/outlines from this static page; no interactive navigation is exported.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool OmitNavigation {get;init;}
    /// <summary>Explicitly discard validated internal object CLICK links from the selected static page. No actions or hit regions are exported or executed.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool OmitObjectLinks {get;init;}
    /// <summary>Explicitly discard the bounded passive attachment index/payload references. Payloads are not embedded or validated as content.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool OmitAttachments {get;init;}
    /// <summary>Explicitly tolerate a bounded passive Document/Extensions subtree and drop it from static SVG output; absent consent refuses rather than silently discarding business XML.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool OmitDocumentExtensions {get;init;}
    /// <summary>Opt-in visual StampAnnot/SESeal picture composition on signed OFDs without signature verification.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool FlattenSignatures {get;init;}
    /// <summary>Opt-in selectable SVG <c>&lt;text&gt;</c> element output instead of glyph <c>&lt;use&gt;</c> outlines.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool EmitTextElements {get;init;}
    /// <summary>Opt-in support for exporting <c>OFD-A</c> and <c>OFD-H</c> (GB/T 48666-2026) documents alongside <c>OFD</c>.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool AllowExtendedDocTypes {get;init;}
    /// <summary>Explicitly omit document CustomTags XML when rendering static visual SVG output.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool OmitCustomTags {get;init;}
}

/// <summary>Bounded static single-page SVG1.1 appearance, with solid/padded gradient paths, embedded
/// outline glyphs and self-contained PNG images. Text is outlined, with separate
/// source Unicode metadata; no selectable SVG text, scripting, external resources
/// or complete Batik/OFD parity. Unsupported content fails before caller output.</summary>
public static partial class SvgPageExporter
{
    public static byte[] Build(OfdReader reader,int pageNumber,SvgPageOptions? options=null)
    {ArgumentNullException.ThrowIfNull(reader);return new Export(reader,options??new()).Build(pageNumber);}
    internal static byte[] BuildWithinBudget(OfdReader reader,int pageNumber,SvgPageOptions options,Action<long> charge)
    {ArgumentNullException.ThrowIfNull(reader);return new Export(reader,options,charge).Build(pageNumber);}
    public static void Write(OfdReader reader,int pageNumber,Stream target,SvgPageOptions? options=null)
    {ArgumentNullException.ThrowIfNull(target);var data=Build(reader,pageNumber,options);target.Write(data);}
    public static void Write(OfdReader reader,int pageNumber,string path,SvgPageOptions? options=null)
    {
        var destination=Path.GetFullPath(path);if(File.Exists(destination)||Directory.Exists(destination))throw new IOException("SVG target already exists.");
        var data=Build(reader,pageNumber,options);var temporary=Path.Combine(Path.GetDirectoryName(destination)!,".ofdrw-svg-"+Guid.NewGuid().ToString("N")+".tmp");
        try{using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(data);File.Move(temporary,destination,false);}finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
    private sealed partial class Export
    {
        private static readonly XNamespace Ns="http://www.w3.org/2000/svg",Xlink="http://www.w3.org/1999/xlink";
        private readonly OfdReader reader;private readonly SvgPageOptions options;private readonly Action<long>? aggregateCharge;
        private readonly XElement defs=new(Ns+"defs");private readonly PdfFonts fonts;
        private sealed record GlyphDefinition(string Id,double Left,double Top,double Right,double Bottom);
        private readonly Dictionary<(SfntFont,ushort),GlyphDefinition> glyphPaths=[];
        private readonly Dictionary<string,(string Id,string Format)> images=new(StringComparer.Ordinal);
        private readonly Dictionary<(string Source,string Mask),(string Id,string Format)> maskedImages=[];
        private readonly HashSet<(string Path,int Instance,OfdId Id)> omittedLinks=[];private readonly HashSet<(string Path,int Instance,OfdId Id)> unsupportedActionOwners=[];
        private Box pageBox;private long work,imagePixels,imageBytes,unicodeUnits;private int nodes,commands,masks,objects,nextId,strokeClipPoints;
        internal Export(OfdReader reader,SvgPageOptions options,Action<long>? aggregateCharge=null){if(options.MaxWork<=0||options.MaxWork>64L*1024*1024||!Enum.IsDefined(options.TextAdvances)||!Enum.IsDefined(options.ImageSources))throw new ArgumentOutOfRangeException(nameof(options));this.reader=reader;this.options=options;this.aggregateCharge=aggregateCharge;fonts=new(new PdfFile(),Charge,options.TextAdvances);}
        private void Charge(long n){if(n<0||n>options.MaxWork-work)throw new InvalidDataException("SVG work budget exceeded.");aggregateCharge?.Invoke(n);work+=n;}
        private XElement E(string name,params object[] content)
        {if(++nodes>200000)throw new InvalidDataException("SVG element budget exceeded.");Charge(1);return new(Ns+name,content);}
        private string Id()=>"ofd"+(++nextId).ToString(CultureInfo.InvariantCulture);
        private static string N(double v)
        {if(!double.IsFinite(v)||Math.Abs(v)>1e9)throw new NotSupportedException("SVG coordinate precision is bounded to finite +/-1e9.");return OfdXml.Number(v);}
        private static string Matrix(AffineMatrix m)=>"matrix("+string.Join(' ',new[]{m.A,m.B,m.C,m.D,m.E,m.F}.Select(N))+")";
        private static string Color(Rgba c)=>$"rgb({c.Red},{c.Green},{c.Blue})";
        private static XAttribute A(string name,object value)=>new(name,value);
        private static bool Bool(XElement e,string name,bool fallback)=>e.Attribute(name)is{}a?XmlConvert.ToBoolean(a.Value):fallback;
        private static string Rule(XElement e)=>((string?)e.Attribute("Rule")??"NonZero")switch{"NonZero"=>"nonzero","Even-Odd"=>"evenodd",_=>throw new InvalidDataException("Unknown SVG source fill rule.")};
        private static void Check(XElement e,string attrs,string children)
        {
            var aa=attrs.Split(' ',StringSplitOptions.RemoveEmptyEntries);var cc=children.Split(' ',StringSplitOptions.RemoveEmptyEntries);
            if(e.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!aa.Contains(a.Name.LocalName)))||e.Elements().Any(c=>c.Name.Namespace!=OfdXml.Namespace||!cc.Contains(c.Name.LocalName)))throw new NotSupportedException("SVG does not support "+e.Name.LocalName+" property/child.");
            foreach(var n in cc.Intersect(new[]{"DocInfo","DocRoot","CommonData","Permissions","VPreferences","Pages","Content","PhysicalBox","ApplicationBox","ContentBox","BleedBox","AbbreviatedData","FillColor","StrokeColor","Clips","Glyphs","MaxUnitID","PageArea","DefaultCS"}))if(e.Elements(OfdXml.Namespace+n).Skip(1).Any())throw new InvalidDataException("Duplicate SVG source "+n+".");
            if(e.Name==OfdXml.Namespace+"Page"&&e.Elements(OfdXml.Namespace+"Area").Skip(1).Any())throw new InvalidDataException("Duplicate SVG page Area.");
        }
        private string ClipBox(Box b)
        {
            b.Validate();var id=Id();defs.Add(E("clipPath",A("id",id),A("clipPathUnits","userSpaceOnUse"),E("rect",A("x",N(b.X)),A("y",N(b.Y)),A("width",N(b.Width)),A("height",N(b.Height)))));return id;
        }
        private XElement Clipped(XElement parent,string id){var g=E("g",A("clip-path","url(#"+id+")"));parent.Add(g);return g;}
        internal byte[] Build(int number)
        {
            var o=options;if(o.DocumentIndex<0||!double.IsFinite(o.PixelsPerMillimeter)||o.PixelsPerMillimeter is<.001 or>1000||o.MaxOutputBytes is<1 or>16*1024*1024)throw new ArgumentException("Invalid bounded SVG page options.");
            var document=reader.GetDocument(o.DocumentIndex);reader.RequireUnrestrictedPermissions(o.DocumentIndex,"SVG page export");
            var docSigned=reader.Root.Documents[o.DocumentIndex].Signatures!=null;
            var docTypeOk=reader.Root.DocType=="OFD"||(o.AllowExtendedDocTypes&&reader.Root.DocType is "OFD-A" or "OFD-H");
            if(!docTypeOk||docSigned&&!o.FlattenSignatures)throw new NotSupportedException("SVG page export requires unsigned OFD; signature appearance handling is unsupported.");
            if(number<1||number>document.Pages.Count)throw new ArgumentOutOfRangeException(nameof(number));
            var root=reader.ReadXmlPart("OFD.xml").Root!;Check(root,"Version DocType","DocBody");var body=root.Elements(OfdXml.Namespace+"DocBody").ElementAt(o.DocumentIndex);Check(body,"","DocInfo DocRoot"+(docSigned&&o.FlattenSignatures?" Signatures":"")+(o.AllowExtendedDocTypes?" Versions":""));
            var stamps=docSigned&&o.FlattenSignatures?SignatureStampOverlay.Load(reader,o.DocumentIndex,Charge):Array.Empty<StampOverlayItem>();
            var doc=reader.ReadXmlPart(reader.GetDocumentPath(o.DocumentIndex)).Root!;
            // A static page is an explicit limited export, not an implicit loss of
            // interactive navigation, embedded payloads or business document XML.
            if(doc.Element(OfdXml.Namespace+"Extensions")!=null&&!o.OmitDocumentExtensions)throw new NotSupportedException("SVG export requires explicit OmitDocumentExtensions consent for passive Document Extensions; static SVG cannot carry extension XML.");
            Check(doc,"","CommonData Permissions VPreferences Pages"+(o.FlattenAnnotations?" Annotations":"")+(o.OmitNavigation?" Bookmarks Outlines":"")+(o.OmitAttachments?" Attachments":"")+(o.OmitCustomTags?" CustomTags":"")+(o.OmitDocumentExtensions?" Extensions":""));
            if(document.CustomTags!=null&&!o.OmitCustomTags||document.Attachments!=null&&!o.OmitAttachments)throw new NotSupportedException("SVG pages do not preserve business XML or attachments without explicit omission.");
            var navigationOmitted=o.OmitNavigation&&doc.Elements().Any(e=>e.Name==OfdXml.Namespace+"Bookmarks"||e.Name==OfdXml.Namespace+"Outlines");
            var attachmentsOmitted=o.OmitAttachments&&document.Attachments!=null;var bookmarkCount=0;var outlineNodes=0;var attachmentEntries=0;var payloadReferences=0;
            if(navigationOmitted)
            {
                var navigation=reader.GetNavigation(o.DocumentIndex);bookmarkCount=navigation.Bookmarks.Count;Charge(navigation.Bookmarks.Sum(b=>32L+b.Name.Length));
                var pending=new Stack<OfdOutline>(navigation.Outlines);
                while(pending.TryPop(out var outline)){if(++outlineNodes>512)throw new InvalidDataException("SVG omitted outline occurrence budget exceeded.");Charge(32L+outline.Title.Length);foreach(var child in outline.Children)pending.Push(child);}
            }
            if(attachmentsOmitted)
            {
                var index=PackagePath.Resolve(PackagePath.Directory(reader.GetDocumentPath(o.DocumentIndex)),document.Attachments!.Trim());
                Charge(reader.GetPartLength(index));var entries=reader.GetAttachments(o.DocumentIndex);attachmentEntries=entries.Count;payloadReferences=entries.Count(e=>e.PartPath!=null);Charge(32L*attachmentEntries);
                // Only the passive bounded index/locations are validated here. No attachment
                // content is decompressed solely for omission; body aliases still render normally.
            }
            _=reader.GetAnnotationAppearances(o.DocumentIndex);var pageLinks=reader.GetPageLinks(number,o.DocumentIndex);var externalLinks=reader.GetPageExternalLinks(number,o.DocumentIndex);foreach(var unsupported in reader.GetPageUnsupportedActions(number,o.DocumentIndex))unsupportedActionOwners.Add((unsupported.SourcePath??throw new InvalidDataException("Validated unsupported action lacks source identity."),unsupported.TemplateInstance,unsupported.ObjectId));
            if((pageLinks.Count!=0||externalLinks.Count!=0)&&!o.OmitObjectLinks)throw new NotSupportedException("SVG interactive page links are unsupported; static omission requires explicit OmitObjectLinks.");
            foreach(var link in pageLinks)
            {
                var path=link.SourcePath??throw new InvalidDataException("Validated SVG object link lacks source identity.");Charge(32L+path.Length);
                if(!omittedLinks.Add((path,link.TemplateInstance,link.ObjectId)))throw new InvalidDataException("Ambiguous SVG omitted-link source identity.");
            }
            foreach(var externalLink in externalLinks)
            {
                var source=externalLink.SourcePath??throw new InvalidDataException("Validated SVG external link lacks source identity.");Charge(32L+source.Length+(long)externalLink.Uri.Length+(externalLink.Base?.Length??0));
                if(!omittedLinks.Add((source,externalLink.TemplateInstance,externalLink.ObjectId)))throw new InvalidDataException("Ambiguous SVG omitted-link source identity.");
            }
            var common=doc.Element(OfdXml.Namespace+"CommonData")??throw new InvalidDataException("Missing CommonData.");Check(common,"","MaxUnitID PageArea PublicRes DocumentRes TemplatePage DefaultCS");
            var host=reader.GetPage(number,o.DocumentIndex);if(host.Templates.Count>=4096)throw new InvalidDataException("SVG template count exceeded.");
            foreach(var path in host.Templates.Select(t=>reader.GetTemplatePath(t.Id,o.DocumentIndex)).Append(reader.GetPagePath(number,o.DocumentIndex)).Distinct())
            {
                var page=reader.ReadXmlPart(path).Root!;Check(page,"","Area Template PageRes Content");if(page.Element(OfdXml.Namespace+"Area")is{}area)Area(area);
                if(page.Element(OfdXml.Namespace+"Content")is{}content){Check(content,"","Layer");foreach(var layer in content.Elements())Check(layer,"ID Type DrawParam","PageBlock TextObject PathObject ImageObject CompositeObject");foreach(var block in content.Descendants(OfdXml.Namespace+"PageBlock"))Check(block,"ID","PageBlock TextObject PathObject ImageObject CompositeObject");}
            }
            if(common.Element(OfdXml.Namespace+"PageArea")is{}da)Area(da);
            pageBox=reader.GetPageBox(number,o.DocumentIndex);var areaModel=reader.GetPageArea(number,o.DocumentIndex);var width=Math.Floor(pageBox.Width*o.PixelsPerMillimeter+.5);var height=Math.Floor(pageBox.Height*o.PixelsPerMillimeter+.5);
            if(width<1||height<1||width>32768||height>32768||width*height>16*1024*1024)throw new NotSupportedException("SVG rounded viewport requires1..32768px edges and at most16M pixels.");
            var svg=E("svg",A("version","1.1"),new XAttribute(XNamespace.Xmlns+"xlink",Xlink),A("width",N(width)),A("height",N(height)),A("viewBox",$"0 0 {N(width)} {N(height)}"),A("overflow","hidden"),A("color-interpolation","sRGB"));
            svg.Add(E("title",reader.Root.Documents[o.DocumentIndex].Info.Title??("OFD page "+number)));
            svg.Add(E("desc","Static page appearance. Embedded outline glyphs; source Unicode metadata is not selectable SVG text. NOT_VERIFIED; no cryptographic validation."));
            var metadataFields=new Dictionary<string,object?>{{"DocumentIndex",o.DocumentIndex},{"PageNumber",number},{"PhysicalBox",pageBox.ToString()},{"ApplicationBox",areaModel.ApplicationBox?.ToString()},{"ContentBox",areaModel.ContentBox?.ToString()},{"BleedBox",areaModel.BleedBox?.ToString()},{"DocInfoXML",OfdXml.CompactText(body.Element(OfdXml.Namespace+"DocInfo")!)},{"PermissionsXML",document.Permissions is{}p?OfdXml.CompactText(p.ToXml()):null},{"ViewPreferencesXML",reader.GetViewPreferences(o.DocumentIndex)is{}v?OfdXml.CompactText(v.ToXml()):null}};
            if(navigationOmitted||attachmentsOmitted)metadataFields.Add("OmittedDocumentContext",new{NavigationOmitted=navigationOmitted,BookmarkCount=bookmarkCount,OutlineNodeCount=outlineNodes,AttachmentsOmitted=attachmentsOmitted,AttachmentEntries=attachmentEntries,PayloadReferences=payloadReferences});
            if(pageLinks.Count!=0)metadataFields.Add("OmittedObjectLinks",new{Count=pageLinks.Count,HostCount=pageLinks.Count(l=>!l.IsTemplate),TemplateInstanceCount=pageLinks.Count(l=>l.IsTemplate),ExplicitRegionCount=pageLinks.Count(l=>l.HasExplicitRegion)});
            var metadata=JsonSerializer.Serialize(metadataFields);
            if(metadata.Length>1024*1024)throw new InvalidDataException("SVG source metadata exceeds1MiB.");svg.Add(E("metadata",metadata));svg.Add(defs);svg.Add(E("rect",A("x","0"),A("y","0"),A("width",N(width)),A("height",N(height)),A("fill","white")));
            var world=E("g",A("transform",Matrix(new(o.PixelsPerMillimeter,0,0,o.PixelsPerMillimeter,-pageBox.X*o.PixelsPerMillimeter,-pageBox.Y*o.PixelsPerMillimeter))));svg.Add(world);var canvas=Clipped(world,ClipBox(pageBox));if(areaModel.ApplicationBox is{}application)canvas=Clipped(canvas,ClipBox(application));
            var sources=reader.GetRenderableSequence(number,o.DocumentIndex);if(sources.Count>4096||sources.Sum(s=>(long)s.Layer.Objects.Count)>4096)throw new InvalidDataException("SVG layer/object budget exceeded.");
            foreach(var source in sources)foreach(var graphic in source.Layer.Objects)Draw(canvas,source,graphic);
            foreach(var stamp in stamps)
            {
                if(stamp.PageRef!=document.Pages[number-1].Id)continue;
                var pngUri="data:image/png;base64,"+Convert.ToBase64String(PngEncoder.EncodeRgba(stamp.Width,stamp.Height,stamp.Rgba));
                var hostGroup=stamp.Clip is{}clip?Clipped(canvas,ClipBox(new(stamp.Boundary.X+clip.X,stamp.Boundary.Y+clip.Y,clip.Width,clip.Height))):canvas;
                hostGroup.Add(E("image",A("x",N(stamp.Boundary.X)),A("y",N(stamp.Boundary.Y)),A("width",N(stamp.Boundary.Width)),A("height",N(stamp.Boundary.Height)),A("preserveAspectRatio","none"),new XAttribute(Xlink+"href",pngUri)));
            }
            if(omittedLinks.Count!=0)throw new InvalidDataException("Validated SVG links were not matched by rendered source objects.");
            var notices=new StringBuilder();foreach(var notice in fonts.Notices()){if(notice.Length>1024*1024-notices.Length)throw new InvalidDataException("SVG font notice budget exceeded.");notices.Append(notice).Append('\n');}if(notices.Length!=0)svg.Add(E("metadata",A("id","ofd-font-notices"),notices.ToString()));
            using var buffer=new LimitedBuffer(o.MaxOutputBytes);using(var writer=XmlWriter.Create(buffer,new XmlWriterSettings{Encoding=new UTF8Encoding(false,true),CloseOutput=false,OmitXmlDeclaration=false,CheckCharacters=true,NewLineChars="\n"}))new XDocument(new XDeclaration("1.0","utf-8",null),svg).WriteTo(writer);return buffer.Bytes();
        }
        private static void Area(XElement area){Check(area,"","PhysicalBox ApplicationBox ContentBox BleedBox");foreach(var b in area.Elements())Check(b,"","");}
        private string Path(PathData source,AffineMatrix? checkTransform=null)
            =>CubicPath(PathGeometry.ToCubics(source),checkTransform);
        private string CubicPath(PathData path,AffineMatrix? checkTransform=null)
        {
            if(path.Commands.Count>500000-commands)throw new InvalidDataException("SVG path/outline command budget exceeded.");commands+=path.Commands.Count;Charge(path.Commands.Count*8L);var b=new StringBuilder();
            foreach(var c in path.Commands)
            {
                b.Append(c.Operator switch{"M"=>"M","L"=>"L","B"=>"C","C"=>"Z",_=>throw new InvalidDataException("Unexpected cubic SVG path operator.")});
                for(var i=0;i<c.Operands.Count;i+=2){var x=c.Operands[i];var y=c.Operands[i+1];if(checkTransform is{}m){var v=m.Transform(new(x,y));_=N(v.X);_=N(v.Y);}b.Append(' ').Append(N(x)).Append(' ').Append(N(y));}
                if(b.Length>4*1024*1024)throw new InvalidDataException("SVG single path byte reservation exceeded.");
            }
            Charge(b.Length);return b.ToString();
        }
        private void Stroke(XElement path,ResolvedGraphicStyle s,string color,double opacity)
        {
            if(s.LineWidth<=0)throw new NotSupportedException("SVG hairline strokes require an explicit policy and are unsupported.");
            if(s.DashPattern.Count>256)throw new InvalidDataException("SVG dash budget exceeded.");var dash=s.DashPattern.ToArray();if(dash.Length%2!=0)dash=dash.Concat(dash).ToArray();var period=dash.Sum();var phase=period==0?0:s.DashOffset%period;if(phase<0)phase+=period;
            var join=s.Join.ToLowerInvariant();var cap=s.Cap.ToLowerInvariant();if(join=="miter"&&s.MiterLimit<1)throw new NotSupportedException("SVG miter joins require limit>=1.");if(join is not("miter"or"round"or"bevel")||cap is not("butt"or"round"or"square"))throw new InvalidDataException("Unknown SVG pen join/cap.");
            path.Add(A("stroke",color),A("stroke-opacity",N(opacity)),A("stroke-width",N(s.LineWidth)),A("stroke-linecap",cap),A("stroke-linejoin",join),A("stroke-miterlimit",N(Math.Max(1,s.MiterLimit))));if(dash.Length!=0)path.Add(A("stroke-dasharray",string.Join(' ',dash.Select(N))),A("stroke-dashoffset",N(phase)));Charge(dash.Length+1);
        }
        private string Axial(ResolvedAxialShading paint,AffineMatrix matrix)
        {
            // userSpaceOnUse is the referencing path's local coordinate system:
            // its enclosing object CTM transforms both the axis and the ink once.
            var determinant=matrix.A*matrix.D-matrix.B*matrix.C;
            if(!double.IsFinite(determinant)||Math.Abs(determinant)<1e-12)throw new NotSupportedException("SVG axial paint requires a stable invertible object CTM.");
            foreach(var point in new[]{paint.Start,paint.End}){var transformed=matrix.Transform(point);_=N(transformed.X);_=N(transformed.Y);}
            var id=Id();var gradient=E("linearGradient",A("id",id),A("gradientUnits","userSpaceOnUse"),A("spreadMethod","pad"),A("color-interpolation","sRGB"),
                A("x1",N(paint.Start.X)),A("y1",N(paint.Start.Y)),A("x2",N(paint.End.X)),A("y2",N(paint.End.Y)));
            var stops=paint.Ramp?.Stops??new[]{new ResolvedGradientStop(0,paint.First),new ResolvedGradientStop(1,paint.Last)};
            foreach(var stop in stops)gradient.Add(E("stop",A("offset",N(stop.Position)),A("stop-color",Color(stop.Color)),A("stop-opacity","1")));
            defs.Add(gradient);return "url(#"+id+")";
        }
        private string AxialExtentClip(ResolvedAxialShading paint,PathData data,AffineMatrix matrix)
        {
            var left=double.PositiveInfinity;var top=left;var right=double.NegativeInfinity;var bottom=right;
            // The cubic control hull encloses all fill ink. Padding only the
            // enclosure avoids an unnecessary clip at an existing path edge.
            foreach(var c in data.Commands)for(var i=0;i<c.Operands.Count;i+=2)
            {Charge(1);left=Math.Min(left,c.Operands[i]);right=Math.Max(right,c.Operands[i]);top=Math.Min(top,c.Operands[i+1]);bottom=Math.Max(bottom,c.Operands[i+1]);}
            left-=1;right+=1;top-=1;bottom+=1;
            if(paint.Start.X!=paint.End.X&&paint.Start.Y!=paint.End.Y)
            {
                var polygon=new AxialHalfPlanes(Charge).Clip(left,top,right,bottom,paint);
                var diagonalId=Id();var diagonalClip=E("clipPath",A("id",diagonalId),A("clipPathUnits","userSpaceOnUse"));
                foreach(var point in polygon){_=N(point.X);_=N(point.Y);var world=matrix.Transform(point);_=N(world.X);_=N(world.Y);}Charge(polygon.Count);
                if(polygon.Count>=3)diagonalClip.Add(E("path",A("d","M "+string.Join(" L ",polygon.Select(p=>N(p.X)+" "+N(p.Y)))+" Z"),A("clip-rule","nonzero")));
                defs.Add(diagonalClip);return diagonalId;
            }
            if(paint.Start.Y==paint.End.Y)
            {
                if(paint.End.X>paint.Start.X){if((paint.Extend&1)==0)left=Math.Max(left,paint.Start.X);if((paint.Extend&2)==0)right=Math.Min(right,paint.End.X);}
                else{if((paint.Extend&1)==0)right=Math.Min(right,paint.Start.X);if((paint.Extend&2)==0)left=Math.Max(left,paint.End.X);}
            }
            else
            {
                if(paint.End.Y>paint.Start.Y){if((paint.Extend&1)==0)top=Math.Max(top,paint.Start.Y);if((paint.Extend&2)==0)bottom=Math.Min(bottom,paint.End.Y);}
                else{if((paint.Extend&1)==0)bottom=Math.Min(bottom,paint.Start.Y);if((paint.Extend&2)==0)top=Math.Max(top,paint.End.Y);}
            }
            var id=Id();var clip=E("clipPath",A("id",id),A("clipPathUnits","userSpaceOnUse"));
            if(right>left&&bottom>top)
            {
                var corners=new[]{new Point(left,top),new Point(right,top),new Point(right,bottom),new Point(left,bottom)};
                foreach(var point in corners){_=N(point.X);_=N(point.Y);var world=matrix.Transform(point);_=N(world.X);_=N(world.Y);}Charge(4);
                // Use endpoint coordinates directly: width subtraction must not
                // move an exact declared gradient endpoint by a rounding step.
                clip.Add(E("path",A("d","M "+string.Join(" L ",corners.Select(p=>N(p.X)+" "+N(p.Y)))+" Z"),A("clip-rule","nonzero")));
            }
            defs.Add(clip);return id;
        }
        private string Radial(ResolvedRadialShading paint,AffineMatrix matrix)
        {
            var determinant=matrix.A*matrix.D-matrix.B*matrix.C;
            if(!double.IsFinite(determinant)||Math.Abs(determinant)<1e-12)throw new NotSupportedException("SVG radial paint requires a stable invertible object CTM.");
            foreach(var x in new[]{paint.Center.X-paint.EndRadius,paint.Center.X+paint.EndRadius})foreach(var y in new[]{paint.Center.Y-paint.EndRadius,paint.Center.Y+paint.EndRadius}){var p=matrix.Transform(new(x,y));_=N(p.X);_=N(p.Y);}
            var id=Id();var gradient=E("radialGradient",A("id",id),A("gradientUnits","userSpaceOnUse"),A("spreadMethod","pad"),A("color-interpolation","sRGB"),
                A("cx",N(paint.Center.X)),A("cy",N(paint.Center.Y)),A("fx",N(paint.Center.X)),A("fy",N(paint.Center.Y)),A("r",N(paint.EndRadius)));
            var stops=paint.Ramp?.Stops??new[]{new ResolvedGradientStop(0,paint.First),new ResolvedGradientStop(1,paint.Last)};var previous=-1d;
            foreach(var stop in stops)
            {
                // SVG1.1 starts at radius0. Moving the first knot to r0/r1
                // retains the constant inner disk without an extra opacity mask.
                var offset=stop.Position==1?1:(paint.StartRadius+(paint.EndRadius-paint.StartRadius)*stop.Position)/paint.EndRadius;
                if(!double.IsFinite(offset)||offset<0||offset>1||previous>=0&&offset-previous<1e-6)throw new NotSupportedException("SVG radial normalized knot intervals require at least1e-6; thin/lossy ramps are not merged silently.");
                previous=offset;gradient.Add(E("stop",A("offset",N(offset)),A("stop-color",Color(stop.Color)),A("stop-opacity","1")));
            }
            defs.Add(gradient);return "url(#"+id+")";
        }
        private string RadialExtentClip(ResolvedRadialShading paint,PathData data,AffineMatrix matrix)
        {
            // Preserve the existing circle bytes when only the outer end is bounded.
            var id=Id();defs.Add(E("clipPath",A("id",id),A("clipPathUnits","userSpaceOnUse"),
                (paint.Extend&1)!=0||paint.StartRadius==0
                ? E("circle",A("cx",N(paint.Center.X)),A("cy",N(paint.Center.Y)),A("r",N(paint.EndRadius)))
                : InnerHole()));return id;
            XElement InnerHole()
            {
                var b=new StringBuilder();var count=0;
                void Circle(double radius)
                {
                    // Center at zero before translation, avoiding cancellation of
                    // tiny radii in center +/- radius endpoint arithmetic.
                    var r=N(radius);var minus=N(-radius);
                    b.Append($"M {r} 0 A {r} {r} 0 1 0 {minus} 0 A {r} {r} 0 1 0 {r} 0 Z ");count+=4;
                }
                if((paint.Extend&2)==0)Circle(paint.EndRadius);
                else
                {
                    var left=double.PositiveInfinity;var top=left;var right=double.NegativeInfinity;var bottom=right;
                    foreach(var c in data.Commands)for(var i=0;i<c.Operands.Count;i+=2)
                    {Charge(1);left=Math.Min(left,c.Operands[i]);right=Math.Max(right,c.Operands[i]);top=Math.Min(top,c.Operands[i+1]);bottom=Math.Max(bottom,c.Operands[i+1]);}
                    if(!double.IsFinite(left))return E("path",A("d",""),A("clip-rule","evenodd"));
                    // Cubic control hull plus one encloses fill ink. The outer
                    // rectangle is never a substitute for the source viewport.
                    left-=1;right+=1;top-=1;bottom+=1;
                    foreach(var corner in new[]{new Point(left,top),new Point(right,top),new Point(right,bottom),new Point(left,bottom)})
                    {_=N(corner.X);_=N(corner.Y);var world=matrix.Transform(corner);_=N(world.X);_=N(world.Y);}Charge(4);
                    left-=paint.Center.X;right-=paint.Center.X;top-=paint.Center.Y;bottom-=paint.Center.Y;
                    b.Append($"M {N(left)} {N(top)} L {N(right)} {N(top)} L {N(right)} {N(bottom)} L {N(left)} {N(bottom)} Z ");count+=5;
                }
                Circle(paint.StartRadius);
                if(count>500000-commands)throw new InvalidDataException("SVG path/outline command budget exceeded.");commands+=count;Charge(count*8L+b.Length);
                return E("path",A("d",b.ToString().TrimEnd()),A("transform",Matrix(new(1,0,0,1,paint.Center.X,paint.Center.Y))),A("clip-rule","evenodd"));
            }
        }
        private GlyphDefinition Glyph(SfntFont font,ushort glyph)
        {
            Charge(1);if(glyphPaths.TryGetValue((font,glyph),out var definition))return definition;
            var outline=fonts.Outline(font,glyph);var id="";double left=0,top=0,right=0,bottom=0;
            if(outline.Commands.Count!=0)
            {
                foreach(var c in outline.Commands)for(var i=0;i<c.Values.Count;i+=2){left=Math.Min(left,c.Values[i]);right=Math.Max(right,c.Values[i]);top=Math.Min(top,c.Values[i+1]);bottom=Math.Max(bottom,c.Values[i+1]);}
                var data=new PathData(outline.Commands.Select(c=>new PathCommand(c.Operator.ToString(),c.Values.ToArray())));id=Id();defs.Add(E("path",A("id",id),A("d",Path(data))));
            }
            definition=new(id,left,top,right,bottom);glyphPaths.Add((font,glyph),definition);return definition;
        }
        private static void GlyphBounds(GlyphDefinition definition,AffineMatrix world)
        {foreach(var p in new[]{new Point(definition.Left,definition.Top),new Point(definition.Right,definition.Top),new Point(definition.Right,definition.Bottom),new Point(definition.Left,definition.Bottom)}){var v=world.Transform(p);_=N(v.X);_=N(v.Y);}}
        private void TextOffsets(XElement text)
        {
            if(options.TextAdvances!=TextAdvanceMode.DeclaredOffsets)return;
            // One explicit glyph for an entire TextCode (liga or UVS) needs no
            // inter-glyph delta. Validate wire structure here; Layout below
            // still validates IDs against the actual embedded font.
            var maps=text.Elements(OfdXml.Namespace+"CGTransform").Any()?TextGlyphMappings.Read(text,65535,Charge):null;
            var position=0;
            foreach(var code in text.Elements(OfdXml.Namespace+"TextCode"))
            {
                var value=code.Value;
                if(value.EnumerateRunes().Take(2).Count()>1&&code.Attribute("DeltaX")==null&&code.Attribute("DeltaY")==null&&
                    !(maps!=null&&maps.TryGetValue(position,out var glyph)&&glyph.Length==value.Length))
                    throw new NotSupportedException("SVG multi-scalar TextCode requires explicit positioning deltas, one whole-code glyph mapping, or explicit FontMetrics compatibility mode.");
                position=checked(position+value.Length);
            }
        }
        private static ResolvedGraphicStyle ClipPen(XElement shape,XElement? parameters)
        {
            string? A(string name)=>(string?)shape.Attribute(name)??(string?)parameters?.Attribute(name);
            double Number(string name,double fallback)=>A(name)is{}v?OfdXml.ParseNumber(v):fallback;
            var width=Number("LineWidth",.353);var limit=Number("MiterLimit",3.528);var offset=Number("DashOffset",0);
            var cap=A("Cap")??"Butt";var join=A("Join")??"Miter";var dash=A("DashPattern")is{}pattern?DrawingParameterDefinition.ParseDashPattern(pattern):[];
            new DrawingParameterDefinition(LineWidth:width,Cap:cap,Join:join,DashPattern:dash,DashOffset:offset,MiterLimit:limit).Validate();
            if(width<=0||width/2==0||width>1e6||!new[]{"Butt","Square"}.Contains(cap,StringComparer.OrdinalIgnoreCase)||!new[]{"Miter","Bevel"}.Contains(join,StringComparer.OrdinalIgnoreCase)||dash.Count!=0)throw new NotSupportedException("SVG clip strokes require positive width<=1e6, Butt/Square cap, Miter/Bevel join and no dash pattern.");
            return new(width,join,cap,offset,dash,limit,new(255,255,255),new(255,255,255),true,255);
        }
        private IEnumerable<PathData> ClipStroke(PathData path,AffineMatrix matrix,ResolvedGraphicStyle style)
        {
            if(path.Commands.Any(c=>c.Operator is not("M"or"S"or"L"or"C")))throw new NotSupportedException("SVG clip strokes support original straight polyline commands only; curves/arcs are unsupported.");
            _=Matrix(matrix);var scale=options.PixelsPerMillimeter*Math.Sqrt(matrix.A*matrix.A+matrix.B*matrix.B+matrix.C*matrix.C+matrix.D*matrix.D);
            Point Device(Point p){var v=matrix.Transform(p);_=N(v.X);_=N(v.Y);return new(v.X*options.PixelsPerMillimeter,v.Y*options.PixelsPerMillimeter);}
            void PointCount(){if(++strokeClipPoints>65536)throw new InvalidDataException("SVG clip stroke point budget exceeded.");Charge(1);}
            var contours=StrokeGeometry.Create(path.Commands.Select(c=>new OutlineCommand(c.Operator=="S"?'M':c.Operator[0],c.Operands)),p=>p,Device,scale,style,Charge,PointCount,allowZeroLineMarkers:false,rejectCollapsedContours:true);
            if(contours.Count==0)throw new NotSupportedException("SVG stroke clip expansion is empty or collapsed.");
            // Finite doubles are exact dyadic rationals. A common2^-1074
            // unit avoids a rounded determinant/area sign near cancellation.
            BigInteger Exact(double v)
            {
                _=N(v);var bits=(ulong)BitConverter.DoubleToInt64Bits(v);var exponent=(int)((bits>>52)&2047);var mantissa=bits&0xfffffffffffffUL;var shift=exponent==0?0:exponent-1;
                Charge(2+(53L+shift+31)/32);var value=new BigInteger(exponent==0?mantissa:mantissa|0x10000000000000UL)<<shift;return (bits>>63)==0?value:-value;
            }
            BigInteger Product(BigInteger a,BigInteger b){Charge(1+((BigInteger.Abs(a).GetBitLength()+31)/32)*((BigInteger.Abs(b).GetBitLength()+31)/32));return a*b;}
            var determinant=Product(Exact(matrix.A),Exact(matrix.D))-Product(Exact(matrix.B),Exact(matrix.C));
            if(determinant.IsZero)throw new NotSupportedException("SVG stroke clip frames must be nonsingular.");
            foreach(var contour in contours)
            {
                Charge(contour.Count*4L+4);var world=contour.Select(matrix.Transform).ToArray();var exact=world.Select(p=>(X:Exact(p.X),Y:Exact(p.Y))).ToArray();var area=BigInteger.Zero;
                for(var i=0;i<exact.Length;i++){var a=exact[i];var b=exact[(i+1)%exact.Length];area+=Product(a.X,b.Y)-Product(a.Y,b.X);}
                if(area.IsZero||area.Sign!=determinant.Sign)throw new NotSupportedException("SVG transformed stroke contour is collapsed or numerically unstable.");
                if(area.Sign<0)Array.Reverse(world);
                yield return new PathData(world.Select((p,i)=>new PathCommand(i==0?"M":"L",p.X,p.Y)).Append(new("C")));
            }
        }
        private void Draw(XElement canvas,SceneLayer source,GraphicObject graphic)
        {
            if(++objects>4096)throw new InvalidDataException("SVG object budget exceeded.");var x=graphic.ToXml();
            switch(graphic.Kind)
            {
                case "PathObject":Check(x,"ID Boundary CTM DrawParam LineWidth Alpha Visible Stroke Fill Rule Cap Join DashOffset DashPattern MiterLimit","AbbreviatedData FillColor StrokeColor Clips Actions");break;
                case "TextObject":Check(x,"ID Boundary CTM DrawParam LineWidth Alpha Visible Font Size HScale CharDirection ReadDirection Weight Italic Stroke Fill","TextCode CGTransform FillColor StrokeColor Clips Actions");break;
                case "ImageObject":Check(x,"ID Boundary CTM DrawParam Alpha Visible ResourceID ImageMask Substitution","Clips Actions");break;
                default:throw new NotSupportedException("SVG primitive unsupported: "+graphic.Kind);
            }
            if(x.Element(OfdXml.Namespace+"Actions")!=null)
            {
                // Never treat consent as permission to ignore arbitrary Actions. Supported Goto/URI links need
                // explicit omission consent and an exact physical source/template occurrence match; well-formed
                // unsupported action kinds are metadata this static exporter does not emit.
                var omitted=options.OmitObjectLinks&&!source.IsAnnotation&&source.CompositeOwnerId==null&&graphic.Id is{}omittedId&&omittedLinks.Remove((source.PagePath,source.TemplateInstance,omittedId));
                if(!omitted&&(source.IsAnnotation||source.CompositeOwnerId!=null||graphic.Id is not{}unsupportedId||!unsupportedActionOwners.Contains((source.PagePath,source.TemplateInstance,unsupportedId))))throw new NotSupportedException("SVG action lacks a validated direct object-link instance.");
            }
            foreach(var id in new[]{source.Layer.DrawParameter,graphic.Style.DrawParameter}.OfType<OfdId>())source.Resources.ValidateDrawingParameters(id);
            var paint=source.ResolvePaintStyle(graphic);var s=paint.Style;if(!s.Visible&&paint.AxialFill==null&&paint.RadialFill==null&&paint.PatternFill==null)return;
            var box=graphic.Boundary??throw new InvalidDataException("SVG primitive needs Boundary.");var matrix=(graphic.Style.Transform??AffineMatrix.Identity).Then(new(1,0,0,1,box.X,box.Y));_=Matrix(matrix);var pattern=paint.PatternFill is{}tiles?PlanPattern(tiles,matrix,box):null;var fillPaint=paint.AxialFill is{}axis?Axial(axis,matrix):paint.RadialFill is{}radial?Radial(radial,matrix):Color(s.Fill);if(!s.Visible)return;
            var group=Clipped(canvas,ClipBox(box));group=Clip(group,source.Resources,graphic.Style.Clips,box,graphic.Style.Transform,paint.AxialFill!=null||paint.RadialFill!=null||paint.PatternFill!=null||graphic.Kind=="TextObject"&&Bool(x,"Stroke",false));var placed=E("g",A("transform",Matrix(matrix)));group.Add(placed);var fill=OpacityMath.Normalize(OpacityMath.Product(s.Fill.Alpha,s.Alpha));var stroke=OpacityMath.Normalize(OpacityMath.Product(s.Stroke.Alpha,s.Alpha));
            switch(graphic.Kind)
            {
                case "PathObject":
                {
                    if(x.Elements(OfdXml.Namespace+"AbbreviatedData").Count()!=1)throw new InvalidDataException("SVG Path requires one AbbreviatedData.");Check(x.Element(OfdXml.Namespace+"AbbreviatedData")!,"","");var data=PathGeometry.ToCubics(graphic.Path!);var d=CubicPath(data,matrix);var path=E("path",A("d",d),A("fill",Bool(x,"Fill",false)?fillPaint:"none"),A("fill-opacity",N(fill)),A("fill-rule",Rule(x)),A("stroke","none"));
                    if(pattern!=null)
                    {
                        if(Bool(x,"Fill",false))placed.Add(PatternFill(pattern,d,Rule(x),fill));
                        if(Bool(x,"Stroke",true)){var outline=E("path",A("d",d),A("fill","none"));Stroke(outline,s,Color(s.Stroke),stroke);placed.Add(outline);}
                        break;
                    }
                    string? extentClip=null;
                    if(Bool(x,"Fill",false))
                    {
                        if(paint.AxialFill is{}limited&&limited.Extend!=3)extentClip=AxialExtentClip(limited,data,matrix);
                        else if(paint.RadialFill is{}circular&&((circular.Extend&2)==0||(circular.Extend&1)==0&&circular.StartRadius>0))extentClip=RadialExtentClip(circular,data,matrix);
                    }
                    if(extentClip!=null)
                    {
                        path.Add(A("clip-path","url(#"+extentClip+")"));placed.Add(path);
                        if(Bool(x,"Stroke",true)){var outline=E("path",A("d",d),A("fill","none"));Stroke(outline,s,Color(s.Stroke),stroke);placed.Add(outline);}
                    }
                    else{if(Bool(x,"Stroke",true)){path.Attribute("stroke")!.Remove();Stroke(path,s,Color(s.Stroke),stroke);}placed.Add(path);}break;
                }
                case "TextObject":
                    var textStroke=Bool(x,"Stroke",false);var textFill=Bool(x,"Fill",true);
                    TextOffsets(x);
                    var run=fonts.Layout(source.Resources,x);var text=string.Concat(run.Glyphs.Select(g=>g.Text));if(text.Length>1024*1024-unicodeUnits)throw new InvalidDataException("SVG source Unicode metadata budget exceeded.");unicodeUnits+=text.Length;placed.Add(A("data-ofd-source-text",text));
                    // Keep validated source metadata, but do not create visible glyph paths.
                    if(!textStroke&&!textFill)break;
                    if(options.EmitTextElements && !textStroke && textFill && run.Glyphs.Count>0)
                    {
                        var fontId=OfdId.Parse(x.RequireAttribute("Font"));
                        var fontRes=source.Resources.GetFont(fontId);
                        var family=string.IsNullOrWhiteSpace(fontRes.FamilyName)?fontRes.FontName:fontRes.FamilyName;
                        var firstG=run.Glyphs[0];
                        var textEl=E("text",
                            A("x",N(firstG.X)),
                            A("y",N(firstG.Y)),
                            A("font-family",family),
                            A("font-size",N(run.Size)),
                            A("fill",Color(s.Fill)),
                            A("fill-opacity",N(fill)),
                            text);
                        if(Math.Abs(run.HorizontalScale-1)>1e-6)
                            textEl.SetAttributeValue("transform",$"translate({N(firstG.X)},0) scale({N(run.HorizontalScale)},1) translate({N(-firstG.X)},0)");
                        placed.Add(textEl);
                        break;
                    }
                    foreach(var glyph in run.Glyphs)
                    {
                        if(textStroke)
                        {
                            var outline=fonts.Outline(run.Font,glyph.Id);if(outline.Commands.Count==0)continue;
                            var strokeMatrix=TextOrientation.GlyphMatrix(run.CharDirection,run.Size/run.Font.UnitsPerEm,run.HorizontalScale,new(glyph.X,glyph.Y));
                            var data=new PathData(outline.Commands.Select(c=>new PathCommand(c.Operator.ToString(),c.Values.ToArray())));
                            var mapped=new PathData(data.Commands.Select(c=>new PathCommand(c.Operator,c.Operands.Chunk(2).SelectMany(v=>{var p=strokeMatrix.Transform(new(v[0],v[1]));return new[]{p.X,p.Y};}).ToArray())));
                            var d=Path(mapped,matrix);var ink=E("path",A("d",d),A("fill","none"));Stroke(ink,s,Color(s.Stroke),stroke);placed.Add(ink);
                            if(textFill)placed.Add(E("path",A("d",d),A("fill",Color(s.Fill)),A("fill-opacity",N(fill))));
                            continue;
                        }
                        var definition=Glyph(run.Font,glyph.Id);
                        if(definition.Id.Length==0)continue;
                        var gm=TextOrientation.GlyphMatrix(run.CharDirection,run.Size/run.Font.UnitsPerEm,run.HorizontalScale,new(glyph.X,glyph.Y));var world=gm.Then(matrix);
                        GlyphBounds(definition,world);
                        placed.Add(E("use",new XAttribute(Xlink+"href","#"+definition.Id),A("transform",Matrix(gm)),A("fill",Color(s.Fill)),A("fill-opacity",N(fill))));
                    }
                    break;
                case "ImageObject":foreach(var p in new[]{new Point(0,0),new Point(1,0),new Point(1,1),new Point(0,1)}){var v=matrix.Transform(p);_=N(v.X);_=N(v.Y);}var image=graphic.ImageMask is{}imageMask?MaskedImage(source.Resources,graphic.SelectImageResource(options.ImageSources),imageMask):Image(source.Resources,graphic.SelectImageResource(options.ImageSources));placed.Add(E("use",new XAttribute(Xlink+"href","#"+image),A("opacity",N(s.Alpha/255d))));break;
            }
        }
        private XElement Clip(XElement parent,ResourceCatalog resources,ClipSet? set,Box boundary,AffineMatrix? transform,bool geometric=false)
        {
            if(set==null)return parent;var root=set.ToXml();var clips=root.Elements().Take(129).ToArray();if(clips.Length>128)throw new InvalidDataException("SVG clip count exceeded.");Check(root,"TransFlag","Clip");
            if(clips.Length>1024-masks)throw new InvalidDataException("SVG mask count exceeded.");
            var plans=new List<List<(XElement Area,XElement Shape)>>();
            foreach(var clip in clips)
            {
                var areas=clip.Elements().Take(129).ToArray();if(areas.Length is<1 or>128)throw new InvalidDataException("SVG clip Area count requires1..128.");Check(clip,"","Area");
                var items=new List<(XElement Area,XElement Shape)>();
                foreach(var area in areas)
                {
                    Charge(1);var children=area.Elements().Take(2).ToArray();if(children.Length!=1)throw new InvalidDataException("SVG clip Area needs one Path or Text.");
                    Check(area,"CTM DrawParam","Path Text");items.Add((area,children[0]));
                }
                var hasStroke=items.Any(v=>v.Shape.Name==OfdXml.Namespace+"Path"&&Bool(v.Shape,"Stroke",true));
                if(hasStroke&&items.Any(v=>v.Shape.Name!=OfdXml.Namespace+"Path"||!Bool(v.Shape,"Stroke",true)||Bool(v.Shape,"Fill",false)))throw new NotSupportedException("SVG stroked Clip groups require exclusively unfilled stroked Paths; mixed filled/Text unions are unsupported.");
                geometric|=hasStroke||items.Any(v=>v.Shape.Name==OfdXml.Namespace+"Text");plans.Add(items);
            }
            foreach(var items in plans)
            {
                masks++;var id=Id();
                // Stroked text, gradient and pattern paints need geometric opaque clipping,
                // not an intermediate RGBA mask that quantizes overlapping ink.
                // Each Area is a filled shape; one clipPath unions its Areas,
                // nested groups intersect Clip elements. Legacy output is retained.
                // A text or stroked Area selects geometric clipping for the entire set,
                // including enclosing Composite viewports. Pure Path sets keep
                // their old mode. Separate silhouettes preserve union/intersection.
                var mask=geometric?E("clipPath",A("id",id),A("clipPathUnits","userSpaceOnUse")):E("mask",A("id",id),A("maskUnits","userSpaceOnUse"),A("maskContentUnits","userSpaceOnUse"),A("x",N(pageBox.X)),A("y",N(pageBox.Y)),A("width",N(pageBox.Width)),A("height",N(pageBox.Height)));
                var strokeCommands=new List<PathCommand>();
                foreach(var (area,item) in items)
                {
                    OfdId? parameter=null;if(area.Attribute("DrawParam")is{}dp){parameter=OfdId.Parse(dp.Value);resources.ValidateDrawingParameters(parameter.Value);}var matrix=item.Attribute("CTM")is{}pm?AffineMatrix.Parse(pm.Value):AffineMatrix.Identity;if(area.Attribute("CTM")is{}am)matrix=matrix.Then(AffineMatrix.Parse(am.Value));if(set.TransformWithObject)matrix=matrix.Then(transform??AffineMatrix.Identity);matrix=matrix.Then(new(1,0,0,1,boundary.X,boundary.Y));
                    if(item.Name==OfdXml.Namespace+"Path")
                    {
                        Check(item,"CTM Stroke Fill Rule LineWidth Cap Join DashOffset DashPattern MiterLimit","AbbreviatedData");var stroke=Bool(item,"Stroke",true);var fill=Bool(item,"Fill",false);if(!stroke&&!fill)throw new NotSupportedException("SVG Path clip needs fill or stroke.");
                        if(item.Elements(OfdXml.Namespace+"AbbreviatedData").Count()!=1)throw new InvalidDataException("SVG clip needs one AbbreviatedData.");Check(item.Element(OfdXml.Namespace+"AbbreviatedData")!,"","");
                        var data=PathData.Parse(item.RequiredText("AbbreviatedData"));var rule=Rule(item);
                        if(stroke)
                        {
                            var pen=ClipPen(item,parameter is{}pid?resources.ResolveDrawingParameters(pid):null);
                            foreach(var polygon in ClipStroke(data,matrix,pen))strokeCommands.AddRange(polygon.Commands);
                        }
                        if(fill){var shape=E("path",A("d",Path(data,matrix)),A("transform",Matrix(matrix)),A("fill","white"),A("fill-rule",rule),A("stroke","none"));if(geometric)shape.Add(A("clip-rule",rule));mask.Add(shape);}
                    }
                    else
                    {
                        Check(item,"Font Size HScale CharDirection ReadDirection Weight Italic CTM Fill Stroke","TextCode CGTransform");if(Bool(item,"Stroke",false)||!Bool(item,"Fill",true))throw new NotSupportedException("SVG Text clipping requires filled unstroked text.");
                        if(!item.Elements(OfdXml.Namespace+"TextCode").Any())throw new InvalidDataException("SVG clip Text needs a TextCode.");_=Matrix(matrix);TextOffsets(item);var run=fonts.Layout(resources,item);
                        foreach(var glyph in run.Glyphs)
                        {
                            var definition=Glyph(run.Font,glyph.Id);if(definition.Id.Length==0)continue;
                            var world=TextOrientation.GlyphMatrix(run.CharDirection,run.Size/run.Font.UnitsPerEm,run.HorizontalScale,new(glyph.X,glyph.Y)).Then(matrix);GlyphBounds(definition,world);
                            mask.Add(E("use",new XAttribute(Xlink+"href","#"+definition.Id),A("transform",Matrix(world)),A("fill","white"),A("fill-rule","nonzero"),A("clip-rule","nonzero"),A("stroke","none")));
                        }
                    }
                }
                // One nonzero path per pure-stroke Clip avoids independent
                // antialiased child silhouettes at shared pen-piece edges.
                if(strokeCommands.Count!=0)mask.Add(E("path",A("d",Path(new PathData(strokeCommands))),A("fill","white"),A("fill-rule","nonzero"),A("clip-rule","nonzero"),A("stroke","none")));
                defs.Add(mask);var g=E("g",A(geometric?"clip-path":"mask","url(#"+id+")"));parent.Add(g);parent=g;
            }
            return parent;
        }
        private string MaskedImage(ResourceCatalog resources,OfdId id,OfdId mask)
        {
            var media=resources.GetMedia(id);var mm=resources.GetMedia(mask);
            if(!media.Type.Equals("Image",StringComparison.OrdinalIgnoreCase)||!mm.Type.Equals("Image",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("SVG ImageMask requires two image resources.");
            var format=EncodedImageFormat.Normalize(media.Format);var mf=EncodedImageFormat.Normalize(mm.Format);EncodedImageFormat.Validate(mf,"PNG");
            var key=(resources.Get(id).DataPath??throw new InvalidDataException("SVG masked image has no data."),resources.Get(mask).DataPath??throw new InvalidDataException("SVG ImageMask has no data."));
            if(maskedImages.TryGetValue(key,out var old)){EncodedImageFormat.Validate(format,old.Format);return old.Id;}
            if(maskedImages.Count>=256)throw new InvalidDataException("SVG masked-image pair limit exceeded.");
            var remaining=(int)Math.Min(4*1024*1024,(8*1024*1024-imagePixels)/3);if(remaining<=0)throw new InvalidDataException("SVG masked-image pixel budget exhausted.");
            var sourceLength=reader.GetPartLength(key.Item1);var maskLength=reader.GetPartLength(key.Item2);
            if(sourceLength>16*1024*1024||maskLength>16*1024*1024)throw new InvalidDataException("SVG ImageMask encoded part limit exceeded before read.");
            if(sourceLength+maskLength>32*1024*1024-imageBytes)throw new InvalidDataException("SVG masked-image byte budget exceeded before read.");
            if(8*(sourceLength+maskLength)>options.MaxWork-work)throw new InvalidDataException("SVG ImageMask input work exceeded before read.");
            var source=reader.ReadPart(key.Item1,16*1024*1024);var maskData=reader.ReadPart(key.Item2,16*1024*1024);imageBytes+=source.Length+maskData.Length;
            var value=BinaryImageMaskDecoder.Decode(source,maskData,new(MaxPixels:remaining,MaxWork:options.MaxWork-work));EncodedImageFormat.Validate(format,value.SourceFormat);Charge(value.WorkUnits);imagePixels+=value.DecodedPixels;
            var image=value.Image;
            // Same conservative PNG encoding reservation as ImageConverter.Normalize;
            // base64/string copies are charged separately before constructing the URL.
            Charge((long)image.Width*image.Height*40+image.Height*16L+4096);
            var png=PngEncoder.EncodeRgba(image.Width,image.Height,image.Rgba);var encodedLength=4L*((png.Length+2)/3);if(encodedLength>options.MaxOutputBytes)throw new InvalidDataException("SVG masked image exceeds output reservation.");Charge(encodedLength*2+64);
            var name=Id();defs.Add(E("image",A("id",name),A("x","0"),A("y","0"),A("width","1"),A("height","1"),A("preserveAspectRatio","none"),new XAttribute(Xlink+"href","data:image/png;base64,"+Convert.ToBase64String(png))));maskedImages.Add(key,(name,value.SourceFormat));return name;
        }
        private string Image(ResourceCatalog resources,OfdId id)
        {
            var media=resources.GetMedia(id);if(!string.Equals(media.Type,"Image",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("SVG resource is not an image.");var path=resources.Get(id).DataPath??throw new InvalidDataException("SVG image lacks data.");var format=EncodedImageFormat.Normalize(media.Format);
            if(images.TryGetValue(path,out var cached)){EncodedImageFormat.Validate(format,cached.Format);return cached.Id;}
            var data=resources.ReadImageData(id);if(data.Length>64*1024*1024-imageBytes)throw new InvalidDataException("SVG image byte budget exceeded.");imageBytes+=data.Length;Charge(data.Length*8L);var actual=EncodedImageFormat.Detect(data);EncodedImageFormat.Validate(format,actual);PngImage image;
            if(actual=="JPEG"){var v=JpegDecoder.Decode(data,new(MaxPixels:4*1024*1024,MaxWork:options.MaxWork-work));Charge(v.WorkUnits);image=new(v.Width,v.Height,v.Rgba);}
            else if(actual=="BMP"){var v=BmpDecoder.Decode(data,new(MaxWork:options.MaxWork-work));Charge(v.WorkUnits);image=new(v.Width,v.Height,v.Rgba);}
            else if(actual=="GIF"){var v=GifDecoder.Decode(data,new(MaxWork:options.MaxWork-work));Charge(v.WorkUnits);image=new(v.Width,v.Height,v.Rgba);}
            else if(actual=="TIFF"){var v=TiffDecoder.Decode(data,new(MaxWork:options.MaxWork-work));Charge(v.WorkUnits);image=new(v.Width,v.Height,v.Rgba);}
            else image=PngImage.Decode(data);imagePixels+=(long)image.Width*image.Height;if(imagePixels>8*1024*1024)throw new InvalidDataException("SVG image pixel budget exceeded.");Charge((long)image.Width*image.Height*4);var png=PngEncoder.EncodeRgba(image.Width,image.Height,image.Rgba);var encodedLength=4L*((png.Length+2)/3);if(encodedLength>options.MaxOutputBytes)throw new InvalidDataException("SVG embedded image exceeds output reservation.");var name=Id();defs.Add(E("image",A("id",name),A("x","0"),A("y","0"),A("width","1"),A("height","1"),A("preserveAspectRatio","none"),new XAttribute(Xlink+"href","data:image/png;base64,"+Convert.ToBase64String(png))));images.Add(path,(name,actual));return name;
        }
    }
    private sealed class LimitedBuffer(int maximum):Stream
    {
        private readonly MemoryStream inner=new();public override bool CanRead=>false;public override bool CanSeek=>false;public override bool CanWrite=>true;public override long Length=>inner.Length;public override long Position{get=>inner.Position;set=>throw new NotSupportedException();}
        public byte[] Bytes()=>inner.ToArray();public override void Flush()=>inner.Flush();public override void Write(byte[] b,int offset,int count)=>Write(b.AsSpan(offset,count));public override void Write(ReadOnlySpan<byte> b){if(b.Length>maximum-inner.Length)throw new InvalidDataException("SVG encoded UTF8 output budget exceeded.");inner.Write(b);}public override void WriteByte(byte b){if(inner.Length>=maximum)throw new InvalidDataException("SVG encoded UTF8 output budget exceeded.");inner.WriteByte(b);}
        public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();protected override void Dispose(bool disposing){if(disposing)inner.Dispose();base.Dispose(disposing);}
    }
}
