using System.Text;
using System.Numerics;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Reader;

namespace Ofdrw.Graphics;

public sealed record PageRasterOptions(int DocumentIndex=0,StrokeBoundaryRule StrokeBoundaries=StrokeBoundaryRule.DeviceSpace)
{
    /// <summary>Opt-in complete-quadrant cap/join sampling; legacy default pixels are retained.</summary>
    public bool QuadrantRoundStrokes {get;init;}
    public Rgba Background {get;init;}=new(255,255,255);
    public ImageSourceMode ImageSources {get;init;}=ImageSourceMode.RejectSubstitution;
    public TextAdvanceMode TextAdvances {get;init;}=TextAdvanceMode.DeclaredOffsets;
    /// <summary>Opt-in advanced rendering: true offscreen group opacity (<c>PageBlock</c>/<c>CompositeObject</c>),
    /// Gouraud/LaGouraud mesh shading, per-stop alpha / focal radial gradients, and multi-object/image tiling patterns.</summary>
    public bool EnableAdvancedGraphics {get;init;}
}

/// <summary>Managed 8x supersampled RGB preview: filled paths, embedded unhinted glyf/CFF
/// text and supported PNG/JPEG/BMP/GIF/TIFF images. Bounded tiles share page budgets and resource caches.
/// Positive-width path strokes are expanded in source coordinates; unsupported semantics fail explicitly.</summary>
public static class PageRasterizer
{
    private const int Samples=8;
    private const int MaxTilePixels=32*1024;
    public static byte[] RenderWithOptions(OfdReader reader,int pageNumber,int width,int height,PageRasterOptions options)
    {
        ArgumentNullException.ThrowIfNull(reader);ArgumentNullException.ThrowIfNull(options);
        if(options.EnableAdvancedGraphics)return AdvancedGraphicsRenderer.RenderPage(reader,pageNumber,width,height,options);
        return RenderCore(reader,pageNumber,width,height,options.DocumentIndex,null,options.StrokeBoundaries,options.Background,options.TextAdvances,options.ImageSources,options.QuadrantRoundStrokes);
    }
    public static byte[] RenderAtPixelsPerMillimeterWithOptions(OfdReader reader,int pageNumber,double pixelsPerMillimeter,PageRasterOptions options)
    {ArgumentNullException.ThrowIfNull(reader);ArgumentNullException.ThrowIfNull(options);var size=SizeAtPixelsPerMillimeter(reader.GetPageBox(pageNumber,options.DocumentIndex),pixelsPerMillimeter);return RenderCore(reader,pageNumber,size.Width,size.Height,options.DocumentIndex,pixelsPerMillimeter,options.StrokeBoundaries,options.Background,options.TextAdvances,options.ImageSources,options.QuadrantRoundStrokes);}
    public static byte[] Render(OfdReader reader,int pageNumber,int width,int height,int documentIndex=0)
        =>RenderCore(reader,pageNumber,width,height,documentIndex,null,StrokeBoundaryRule.DeviceSpace,new(255,255,255));

    /// <summary>Explicit native path-stroke boundary convention. SourceSpace is
    /// a managed opt-in with representation-dependent boundary pixels, not a
    /// change to the default renderer or an OFD/Java compatibility promise.</summary>
    public static byte[] Render(OfdReader reader,int pageNumber,int width,int height,int documentIndex,StrokeBoundaryRule strokeBoundaries)
        =>RenderCore(reader,pageNumber,width,height,documentIndex,null,strokeBoundaries,new(255,255,255));

    /// <summary>Opaque RGB background is composed before any drawing. This does
    /// not replace white ink or create transparency; old Render signatures and
    /// white defaults are unchanged.</summary>
    public static byte[] RenderOnBackground(OfdReader reader,int pageNumber,int width,int height,Rgba background,int documentIndex=0,StrokeBoundaryRule strokeBoundaries=StrokeBoundaryRule.DeviceSpace)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return RenderCore(reader,pageNumber,width,height,documentIndex,null,strokeBoundaries,background);
    }

    /// <summary>Ceil-sized opaque preview at an exact physical scale; fractional edge samples
    /// outside PhysicalBox remain white. Existing native drawing limits still apply.</summary>
    public static byte[] RenderAtPixelsPerMillimeter(OfdReader reader,int pageNumber,double pixelsPerMillimeter,int documentIndex=0)
    {
        ArgumentNullException.ThrowIfNull(reader);var size=SizeAtPixelsPerMillimeter(reader.GetPageBox(pageNumber,documentIndex),pixelsPerMillimeter);
        return RenderCore(reader,pageNumber,size.Width,size.Height,documentIndex,pixelsPerMillimeter,StrokeBoundaryRule.DeviceSpace,new(255,255,255));
    }
    public static byte[] RenderAtPixelsPerMillimeter(OfdReader reader,int pageNumber,double pixelsPerMillimeter,int documentIndex,StrokeBoundaryRule strokeBoundaries)
    {
        ArgumentNullException.ThrowIfNull(reader);if(!Enum.IsDefined(strokeBoundaries))throw new ArgumentOutOfRangeException(nameof(strokeBoundaries));
        var size=SizeAtPixelsPerMillimeter(reader.GetPageBox(pageNumber,documentIndex),pixelsPerMillimeter);
        return RenderCore(reader,pageNumber,size.Width,size.Height,documentIndex,pixelsPerMillimeter,strokeBoundaries,new(255,255,255));
    }
    /// <summary>Physical-scale opaque RGB preview. Fractional storage samples
    /// outside PhysicalBox retain the selected background, never page ink.</summary>
    public static byte[] RenderAtPixelsPerMillimeterOnBackground(OfdReader reader,int pageNumber,double pixelsPerMillimeter,Rgba background,int documentIndex=0,StrokeBoundaryRule strokeBoundaries=StrokeBoundaryRule.DeviceSpace,bool allowSignedContent=false)
    {
        ArgumentNullException.ThrowIfNull(reader);if(background.Alpha!=255)throw new NotSupportedException("Native RGB previews require an opaque background.");
        if(!Enum.IsDefined(strokeBoundaries))throw new ArgumentOutOfRangeException(nameof(strokeBoundaries));
        var size=SizeAtPixelsPerMillimeter(reader.GetPageBox(pageNumber,documentIndex),pixelsPerMillimeter);
        return RenderCore(reader,pageNumber,size.Width,size.Height,documentIndex,pixelsPerMillimeter,strokeBoundaries,background,allowSignedContent:allowSignedContent);
    }
    public static (int Width,int Height) SizeAtPixelsPerMillimeter(Box box,double pixelsPerMillimeter)
    {
        var x=box.Width*pixelsPerMillimeter;var y=box.Height*pixelsPerMillimeter;
        if(!double.IsFinite(pixelsPerMillimeter)||pixelsPerMillimeter<=0||!double.IsFinite(x)||!double.IsFinite(y)||x<=0||y<=0||x>1024*1024||y>1024*1024)throw new ArgumentOutOfRangeException(nameof(pixelsPerMillimeter),"Finite positive density and bounded physical extent required.");
        var width=(int)Math.Ceiling(x);var height=(int)Math.Ceiling(y);
        if((long)width*height>1024*1024)throw new ArgumentOutOfRangeException(nameof(pixelsPerMillimeter),"Page preview is limited to1M pixels.");return(width,height);
    }
    private static byte[] RenderCore(OfdReader reader,int pageNumber,int width,int height,int documentIndex,double? density,StrokeBoundaryRule strokeBoundaries,Rgba background,TextAdvanceMode textAdvances=TextAdvanceMode.DeclaredOffsets,ImageSourceMode imageSources=ImageSourceMode.RejectSubstitution,bool quadrantRoundStrokes=false,bool allowSignedContent=false)
    {
        if(!Enum.IsDefined(imageSources))throw new ArgumentOutOfRangeException(nameof(imageSources));
        if(!Enum.IsDefined(textAdvances))throw new ArgumentOutOfRangeException(nameof(textAdvances));
        if(background.Alpha!=255)throw new NotSupportedException("Native RGB previews require an opaque background.");
        if(!Enum.IsDefined(strokeBoundaries))throw new ArgumentOutOfRangeException(nameof(strokeBoundaries));
        if(width<=0||height<=0||(long)width*height>1024*1024)throw new ArgumentOutOfRangeException(nameof(width),"Page preview is limited to 1M pixels.");
        var tiles=new List<(int X,int Y,int Width,int Height)>();
        void Split(int x,int y,int tw,int th)
        {
            if((long)tw*th<=MaxTilePixels){tiles.Add((x,y,tw,th));return;}
            if(tw>=th){var half=tw/2;Split(x,y,half,th);Split(x+half,y,tw-half,th);}
            else{var half=th/2;Split(x,y,tw,half);Split(x,y+half,tw,th-half);}
        }
        Split(0,0,width,height);
        var maximumTilePixels=tiles.Max(t=>t.Width*t.Height);var state=new PageState(reader,pageNumber,documentIndex,maximumTilePixels*Samples*Samples/32,strokeBoundaries,background,textAdvances,imageSources,quadrantRoundStrokes,allowSignedContent);
        // One reused buffer: at most48MiB, even for extreme output aspect ratios.
        var pixels=new double[maximumTilePixels*Samples*Samples*3];
        var result=new byte[width*height*3];
        foreach(var tile in tiles)new Canvas(state,width,height,tile.X,tile.Y,tile.Width,tile.Height,pixels,density).Draw(result);
        return result;
    }
    private sealed record MaskShape(List<List<Point>> Contours,bool EvenOdd);
    private sealed record ClipPlan(List<List<MaskShape>> Groups);
    private sealed class PageState
    {
        internal readonly OfdReader Reader;
        internal readonly Box Box;
        internal readonly Box? ApplicationBox;
        internal readonly IReadOnlyList<SceneLayer> Sources;
        internal long Work, Intersections, FontBytes, ImagePixels, ExactGeometryBytes;
        internal bool StrokeScratchReserved;
        internal readonly bool QuadrantRoundStrokes;
        internal readonly StrokeBoundaryRule StrokeBoundaries;
        internal readonly Rgba Background;
        internal readonly TextAdvanceMode TextAdvances;
        internal readonly ImageSourceMode ImageSources;
        internal readonly Dictionary<(GraphicObject,ResolvedTilingPattern),ExactPatternSampler> Patterns=[];
        internal int Segments, OutlineCommands;
        internal readonly HashSet<SfntFont> Fonts=[];
        internal readonly Dictionary<(SfntFont,ushort),GlyphOutline> Outlines=[];
        internal readonly Dictionary<string,(PngImage Image,string Format)> Images=new(StringComparer.Ordinal);
        internal readonly Dictionary<(string Source,string Mask),(PngImage Image,string Format)> MaskedImages=[];
        internal readonly Dictionary<GraphicObject,ExactStrokeScan> Strokes=[];
        internal readonly Dictionary<GraphicObject,List<List<Point>>> FillPaths=[];
        internal readonly Dictionary<GraphicObject,PathData> Paths=[];
        internal readonly Dictionary<GraphicObject,List<List<List<Point>>>> TextPaths=[];
        internal readonly Dictionary<GraphicObject,List<List<List<Point>>>> TextStrokes=[];
        internal readonly Dictionary<GraphicObject,ClipPlan> Clips=[];
        internal readonly Dictionary<(SceneLayer,GraphicObject),ResolvedPaintStyle> Paints=[];
        internal readonly int MaskWords;
        internal uint[]? MaskTotal,MaskGroup;
        internal void Charge(long n=1){Work+=n;if(Work>64*1024*1024)throw new InvalidDataException("Page drawing work limit exceeded.");}
        internal PageState(OfdReader reader,int page,int doc,int maskWords,StrokeBoundaryRule strokeBoundaries,Rgba background,TextAdvanceMode textAdvances,ImageSourceMode imageSources,bool quadrantRoundStrokes,bool allowSignedContent=false)
        {
            Reader=reader;QuadrantRoundStrokes=quadrantRoundStrokes;StrokeBoundaries=strokeBoundaries;Background=background;TextAdvances=textAdvances;ImageSources=imageSources;
            if(!allowSignedContent&&reader.Root.Documents[doc].Signatures!=null)throw new NotSupportedException("Native preview of signed OFD requires signature appearance handling.");
            reader.RequireUnrestrictedPermissions(doc,"Native rendering");
            _=reader.GetPageLinks(page,doc);
            MaskWords=maskWords;
            Box=reader.GetPageBox(page,doc);ApplicationBox=reader.GetPageArea(page,doc).ApplicationBox;var host=reader.GetPage(page,doc);
            if(host.Templates.Count>=4096)throw new InvalidDataException("Page template reference limit exceeded.");
            foreach(var path in host.Templates.Select(t=>reader.GetTemplatePath(t.Id,doc)).Append(reader.GetPagePath(page,doc)).Distinct())
            {
                var root=reader.ReadXmlPart(path).Root!;
                if(root.Elements().Any(e=>e.Name.Namespace!=OfdXml.Namespace||!new[]{"Area","Template","PageRes","Content"}.Contains(e.Name.LocalName)))throw new NotSupportedException("Unsupported Page child.");
                if(root.Elements(OfdXml.Namespace+"Content").Count()>1)throw new InvalidDataException("Duplicate page Content.");
                var content=root.Element(OfdXml.Namespace+"Content");
                if(content?.Elements().Any(e=>e.Name!=OfdXml.Namespace+"Layer")==true || content?.Descendants(OfdXml.Namespace+"PageBlock").Any(e=>e.Attributes().Any(a=>!a.IsNamespaceDeclaration&&a.Name!="ID"))==true || content?.Elements().Any(e=>e.Attributes().Any(a=>!a.IsNamespaceDeclaration&&!new[]{"ID","Type","DrawParam"}.Contains(a.Name.ToString())))==true)throw new NotSupportedException("Unsupported Content/Layer/PageBlock properties.");
            }
            Sources=reader.GetRenderableSequence(page,doc);
            if(Sources.Count>4096)throw new InvalidDataException("Page layer limit exceeded.");
            if(Sources.Sum(s=>(long)s.Layer.Objects.Count)>4096)throw new InvalidDataException("Page object limit exceeded.");
        }
    }
    private sealed class Canvas(PageState state,int fullWidth,int fullHeight,int left,int top,int width,int height,double[] pixels,double? density)
    {
        private readonly int w=width*Samples,h=height*Samples;
        private void Charge(long n=1)=>state.Charge(n);
        private void CountPoint(){if(++state.Segments>200000)throw new InvalidDataException("Flattened page segment limit exceeded.");Charge();}
        private double DeviceScale(AffineMatrix matrix)
        {
            var sx=density is{}ppm?ppm*Samples:fullWidth*Samples/state.Box.Width;var sy=density is{}ppmY?ppmY*Samples:fullHeight*Samples/state.Box.Height;
            var values=new[]{matrix.A*sx,matrix.B*sy,matrix.C*sx,matrix.D*sy};var max=values.Max(v=>Math.Abs(v));
            if(!double.IsFinite(max))throw new InvalidDataException("Stroke device scale is numerically unstable.");
            return max==0?0:max*Math.Sqrt(values.Sum(v=>Math.Pow(v/max,2)));
        }
        private List<List<Point>> ToDevice(List<List<Point>> contours)=>contours.Select(c=>c.Select(p=>{Charge();return Device(p);}).ToList()).ToList();
        private Point Device(Point p)
        {
            if(!double.IsFinite(p.X)||!double.IsFinite(p.Y)||Math.Abs(p.X)>1e9||Math.Abs(p.Y)>1e9)throw new InvalidDataException("Drawing coordinate limit exceeded.");
            var x=density is{}ppm?(p.X-state.Box.X)*ppm*Samples-left*Samples:(p.X-state.Box.X)*fullWidth*Samples/state.Box.Width-left*Samples;var y=density is{}ppmY?(p.Y-state.Box.Y)*ppmY*Samples-top*Samples:(p.Y-state.Box.Y)*fullHeight*Samples/state.Box.Height-top*Samples;
            if(!double.IsFinite(x)||!double.IsFinite(y)||Math.Abs(x)>1e12||Math.Abs(y)>1e12)throw new InvalidDataException("Device coordinate limit exceeded.");
            return new(x,y);
        }
        private Point World(int x,int y)=>density is{}ppm?new(state.Box.X+(x+left*Samples+0.5)/(ppm*Samples),state.Box.Y+(y+top*Samples+0.5)/(ppm*Samples)):new(state.Box.X+(x+left*Samples+0.5)*state.Box.Width/(fullWidth*Samples),state.Box.Y+(y+top*Samples+0.5)*state.Box.Height/(fullHeight*Samples));
        internal void Draw(byte[] result)
        {
            if(state.Background==new Rgba(255,255,255))Array.Fill(pixels,255d,0,w*h*3);
            else
            {
                // A fixed64-sample initialization per bounded output pixel.
                // Preserve the old white fast path and its work accounting.
                Charge((long)width*height);
                for(var i=0;i<w*h;i++){var at=i*3;pixels[at]=state.Background.Red;pixels[at+1]=state.Background.Green;pixels[at+2]=state.Background.Blue;}
            }
            foreach(var source in state.Sources)
                foreach(var graphic in source.Layer.Objects)
                {
                    Charge();if(source.Layer.DrawParameter is{}layerPen)ValidateParameters(source.Resources,layerPen);if(graphic.Style.DrawParameter is{}ownPen)ValidateParameters(source.Resources,ownPen);if(!state.Paints.TryGetValue((source,graphic),out var paint)){paint=source.ResolvePaintStyle(graphic);state.Paints.Add((source,graphic),paint);}var style=paint.Style;if(!style.Visible)continue;
                    var xml=graphic.ToXml();var boundary=graphic.Boundary??throw new InvalidDataException("Graphic has no Boundary.");
                    var matrix=(graphic.Style.Transform??AffineMatrix.Identity).Then(new(1,0,0,1,boundary.X,boundary.Y));
                    var clip=CompileClip(source.Resources,graphic,boundary,graphic.Style.Transform);
                    var color=style.Fill;var opacity=OpacityMath.Product(color.Alpha,style.Alpha);
                    switch(graphic.Kind)
                    {
                        case "PathObject":
                            Check(xml,"ID Boundary CTM DrawParam LineWidth Alpha Visible Stroke Fill Rule Cap Join DashOffset DashPattern MiterLimit","AbbreviatedData FillColor StrokeColor Clips Actions");
                            var rule=(string?)xml.Attribute("Rule")??"NonZero";if(rule is not("NonZero" or "Even-Odd"))throw new InvalidDataException("Unknown path fill rule.");
                            if(xml.Elements(OfdXml.Namespace+"AbbreviatedData").Count()!=1)throw new InvalidDataException("Path requires one AbbreviatedData.");
                            Check(xml.Element(OfdXml.Namespace+"AbbreviatedData")!,"","");
                            if(!state.Paths.TryGetValue(graphic,out var path))
                            {path=graphic.Path!;if(path.Commands.Any(c=>c.Operator=="A")){Charge(path.Commands.Count);path=PathGeometry.ToCubics(path);}state.Paths.Add(graphic,path);}
                            var commands=path.Commands.Select(c=>new OutlineCommand(c.Operator=="S"?'M':c.Operator[0],c.Operands));
                            if(Bool(xml,"Fill",false))
                            {
                                if(!state.FillPaths.TryGetValue(graphic,out var contours)){contours=Flatten(commands,p=>matrix.Transform(p),Device);state.FillPaths.Add(graphic,contours);}
                                Fill(ToDevice(contours),boundary,clip,color,opacity,rule=="Even-Odd",paint.AxialFill,matrix,paint.RadialFill,paint.PatternFill,graphic);
                            }
                            if(Bool(xml,"Stroke",true))
                            {
                                if(!state.Strokes.TryGetValue(graphic,out var contours))
                                {
                                    var sourceContours=StrokeGeometry.Create(commands,p=>p,p=>Device(matrix.Transform(p)),DeviceScale(matrix),style,Charge,CountPoint,
                                        allowZeroLineMarkers:!graphic.Path!.Commands.Any(c=>c.Operator=="A"),quadrantCircles:state.QuadrantRoundStrokes);
                                    var available=4*1024*1024-state.ExactGeometryBytes+(state.StrokeScratchReserved?ExactStrokeScan.ScratchReserve:0);
                                    contours=new ExactStrokeScan(sourceContours,graphic.Style.Transform??AffineMatrix.Identity,boundary,state.Box,fullWidth,fullHeight,density,Charge,available,state.StrokeBoundaries==StrokeBoundaryRule.SourceSpace);
                                    state.ExactGeometryBytes+=contours.StorageBytes+(state.StrokeScratchReserved?0:ExactStrokeScan.ScratchReserve);
                                    state.StrokeScratchReserved=true;state.Strokes.Add(graphic,contours);
                                }
                                var strokeOpacity=OpacityMath.Product(style.Stroke.Alpha,style.Alpha);
                                contours.Scan(left*Samples,top*Samples,w,h,(y,first,last)=>
                                {
                                    Covered(clip,y,first,last,(a,b)=>{Charge((long)(b-a)*(1+(clip==null?0:1)));for(var x=a;x<b;x++)if(Inside(x,y,boundary,null))Blend(x,y,style.Stroke,strokeOpacity);});
                                },n=>{state.Intersections+=n;if(state.Intersections>2000000)throw new InvalidDataException("Page scan intersection limit exceeded.");});
                            }
                            break;
                        case "TextObject":Text(source,graphic,xml,matrix,boundary,clip,style);break;
                        case "ImageObject":
                            Check(xml,"ID Boundary CTM DrawParam Alpha Visible ResourceID ImageMask Substitution","Clips Actions");
                            Image(LoadObjectImage(source.Resources,graphic),matrix,boundary,clip,style.Alpha);break;
                        default:throw new NotSupportedException($"Page drawing does not support {graphic.Name}.");
                    }
                }
            // Ceil is storage extent, not rescaling of PhysicalBox. Discard all
            // outside samples after composition, including exact pattern paint.
            if(density is{}physicalPPM)
                for(var y=0;y<h;y++)for(var x=0;x<w;x++)
                    if(x+left*Samples+0.5>=state.Box.Width*physicalPPM*Samples||y+top*Samples+0.5>=state.Box.Height*physicalPPM*Samples)
                    {var at=(y*w+x)*3;pixels[at]=state.Background.Red;pixels[at+1]=state.Background.Green;pixels[at+2]=state.Background.Blue;}
            for(var y=0;y<height;y++)for(var x=0;x<width;x++)for(var c=0;c<3;c++)
            {
                // Preserve low-order terms until the final average. A rotated lattice
                // visits the same64 samples in another order; plain summation could
                // put a true half-channel on either side of final RGB rounding.
                // Neumaier compensation adds only constant scratch/work per sample;
                // no sample, coverage, alpha or intermediate8-bit quantization changes.
                double sum=0,correction=0;
                for(var sy=0;sy<Samples;sy++)for(var sx=0;sx<Samples;sx++)
                {
                    var value=pixels[((y*Samples+sy)*w+x*Samples+sx)*3+c];var next=sum+value;
                    correction+=Math.Abs(sum)>=Math.Abs(value)?(sum-next)+value:(value-next)+sum;sum=next;
                }
                result[((y+top)*fullWidth+x+left)*3+c]=OpacityMath.Quantize((sum+correction)/(Samples*Samples));
            }
        }
        private static bool Bool(XElement e,string attr,bool fallback)=>e.Attribute(attr)is{}a?XmlConvert.ToBoolean(a.Value):fallback;
        private static void Check(XElement e,string attrs,string children)
        {
            var allowedAttrs=attrs.Split(' ');var allowedChildren=children.Split(' ');
            if(e.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||!allowedAttrs.Contains(a.Name.LocalName)))||e.Elements().Any(c=>c.Name.Namespace!=OfdXml.Namespace||!allowedChildren.Contains(c.Name.LocalName)))throw new NotSupportedException($"Unsupported {e.Name.LocalName} property/child.");
        }
        private void ValidateParameters(ResourceCatalog resources,OfdId id)
        {
            Charge(1);resources.ValidateDrawingParameters(id);
        }
        private uint[]? CompileClip(ResourceCatalog resources,GraphicObject graphic,Box boundary,AffineMatrix? objectTransform)
        {
            var set=graphic.Style.Clips;if(set==null)return null;
            if(!state.Clips.TryGetValue(graphic,out var plan))
            {
                var root=set.ToXml();Check(root,"TransFlag","Clip");if(root.Elements().Count()>128)throw new InvalidDataException("Native clip group count exceeded.");
                var groups=new List<List<MaskShape>>();
                foreach(var group in root.Elements())
                {
                    Charge();Check(group,"","Area");var areas=group.Elements().ToArray();if(areas.Length is <1 or >128)throw new InvalidDataException("Native clip Area count outside1..128.");var shapes=new List<MaskShape>();
                    foreach(var area in areas)
                    {
                        Charge();Check(area,"CTM DrawParam","Path Text");var items=area.Elements().ToArray();if(items.Length!=1)throw new InvalidDataException("Clip Area needs one Path or Text.");var item=items[0];
                        var matrix=item.Attribute("CTM")is{}pm?AffineMatrix.Parse(pm.Value):AffineMatrix.Identity;
                        if(area.Attribute("CTM")is{}am)matrix=matrix.Then(AffineMatrix.Parse(am.Value));if(set.TransformWithObject)matrix=matrix.Then(objectTransform??AffineMatrix.Identity);matrix=matrix.Then(new(1,0,0,1,boundary.X,boundary.Y));
                        XElement? parameters=null;if(area.Attribute("DrawParam")is{}dp){var id=OfdId.Parse(dp.Value);ValidateParameters(resources,id);parameters=resources.ResolveDrawingParameters(id);}
                        var style=ClipStyle(item,parameters);
                        void Paint(IEnumerable<OutlineCommand> commands,Func<Point,Point> map,bool fill,bool stroke,bool evenOdd,bool allowZeroLineMarkers=true)
                        {
                            if(fill)shapes.Add(new(Flatten(commands,p=>matrix.Transform(map(p)),Device),evenOdd));
                            if(stroke)shapes.Add(new(StrokeGeometry.Create(commands,map,p=>Device(matrix.Transform(p)),DeviceScale(matrix),style,Charge,CountPoint,allowZeroLineMarkers,quadrantCircles:state.QuadrantRoundStrokes).Select(c=>c.Select(matrix.Transform).ToList()).ToList(),false));
                        }
                        if(item.Name==OfdXml.Namespace+"Path")
                        {
                            Check(item,"Stroke Fill Rule CTM LineWidth Cap Join DashOffset DashPattern MiterLimit","AbbreviatedData");
                            if(item.Elements(OfdXml.Namespace+"AbbreviatedData").Count()!=1)throw new InvalidDataException("Clip Path needs one AbbreviatedData.");
                            Check(item.Element(OfdXml.Namespace+"AbbreviatedData")!,"","");
                            var data=PathData.Parse(item.RequiredText("AbbreviatedData"));var containsArcs=data.Commands.Any(c=>c.Operator=="A");if(containsArcs){Charge(data.Commands.Count);data=PathGeometry.ToCubics(data);}
                            var rule=(string?)item.Attribute("Rule")??"NonZero";if(rule is not("NonZero" or "Even-Odd"))throw new InvalidDataException("Unknown clip fill rule.");
                            Paint(data.Commands.Select(c=>new OutlineCommand(c.Operator=="S"?'M':c.Operator[0],c.Operands)),p=>p,Bool(item,"Fill",false),Bool(item,"Stroke",true),rule=="Even-Odd",allowZeroLineMarkers:!containsArcs);
                        }
                        else
                        {
                            Check(item,"Font Size HScale CharDirection ReadDirection Weight Italic CTM Fill Stroke LineWidth Cap Join DashOffset DashPattern MiterLimit","TextCode CGTransform");
                            // Glyph size/HScale is applied before the millimetre pen; Area/object CTMs follow it.
                            GlyphOutlines(resources,item,(outline,map)=>Paint(outline.Commands,map,Bool(item,"Fill",true),Bool(item,"Stroke",false),false));
                        }
                    }
                    groups.Add(shapes);
                }
                plan=new(groups);state.Clips.Add(graphic,plan);
            }
            if(plan.Groups.Count==0)return null;
            var length=(w*h+31)/32;var maskTotal=state.MaskTotal??=new uint[state.MaskWords];var maskGroup=state.MaskGroup??=new uint[state.MaskWords];Charge(length);Array.Fill(maskTotal,uint.MaxValue,0,length);
            foreach(var group in plan.Groups)
            {
                Charge(length);Array.Clear(maskGroup,0,length);
                foreach(var shape in group)
                    Scan(ToDevice(shape.Contours),shape.EvenOdd,(y,first,last)=>
                    {
                        SetBits(maskGroup,y*w+first,last-first);
                    });
                Charge(length);for(var i=0;i<length;i++)maskTotal[i]&=maskGroup[i];
            }
            return maskTotal;
        }
        private void SetBits(uint[] bits,int start,int count)
        {
            var end=start+count;while(start<end){Charge();var take=Math.Min(end-start,32-(start&31));var mask=take==32?uint.MaxValue:((1u<<take)-1)<<(start&31);bits[start>>5]|=mask;start+=take;}
        }
        // Inspect bounded mask words, then visit only set runs. Empty sample regions
        // perform no World/inverse-image/Blend work. Charges track the actual visits.
        private void Covered(uint[]? clip,int y,int first,int last,Action<int,int> paint)
        {
            if(clip==null){paint(first,last);return;}
            var start=y*w+first;var end=y*w+last;
            while(start<end)
            {
                Charge();var take=Math.Min(end-start,32-(start&31));var bits=clip[start>>5]>>(start&31);
                if(take<32)bits&=(1u<<take)-1;
                while(bits!=0)
                {
                    Charge();var skip=BitOperations.TrailingZeroCount(bits);var run=BitOperations.TrailingZeroCount(~(bits>>skip));run=Math.Min(run,take-skip);
                    var x=start-y*w+skip;paint(x,x+run);
                    var consumed=skip+run;bits=consumed==32?0:bits>>consumed;start+=consumed;take-=consumed;
                }
                start+=take;
            }
        }
        private static ResolvedGraphicStyle ClipStyle(XElement shape,XElement? parameters)
        {
            string? A(string name)=>(string?)shape.Attribute(name)??(string?)parameters?.Attribute(name);
            double Number(string name,double fallback)=>A(name)is{}v?OfdXml.ParseNumber(v):fallback;
            var width=Number("LineWidth",.353);var miter=Number("MiterLimit",3.528);var offset=Number("DashOffset",0);var dash=A("DashPattern")?.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).Select(OfdXml.ParseNumber).ToArray()??[];
            if(width<0||miter<0||dash.Any(v=>v<0)||dash.Length>0&&dash.All(v=>v==0))throw new InvalidDataException("Invalid native clip pen parameters.");
            var cap=A("Cap")??"Butt";var join=A("Join")??"Miter";
            if(!new[]{"Butt","Round","Square"}.Contains(cap,StringComparer.OrdinalIgnoreCase)||!new[]{"Miter","Round","Bevel"}.Contains(join,StringComparer.OrdinalIgnoreCase))throw new InvalidDataException("Unknown native clip pen cap/join.");
            return new(width,join,cap,offset,Array.AsReadOnly(dash),miter,new(255,255,255),new(255,255,255),true,255);
        }
        private void Text(SceneLayer source,GraphicObject graphic,XElement xml,AffineMatrix matrix,Box boundary,uint[]? clip,ResolvedGraphicStyle style)
        {
            Check(xml,"ID Boundary CTM DrawParam LineWidth Alpha Visible Font Size HScale CharDirection ReadDirection Weight Italic Stroke Fill","TextCode CGTransform FillColor StrokeColor Clips Actions");
            var stroke=Bool(xml,"Stroke",false);var fill=Bool(xml,"Fill",true);if(!stroke&&!fill)return;
            if(!state.TextPaths.TryGetValue(graphic,out var paths))
            {
                paths=[];var strokes=new List<List<List<Point>>>();
                GlyphOutlines(source.Resources,xml,(outline,map)=>{
                    paths.Add(fill?Flatten(outline.Commands,p=>matrix.Transform(map(p)),Device):[]);
                    if(stroke)strokes.Add(StrokeGeometry.Create(outline.Commands,map,p=>Device(matrix.Transform(p)),DeviceScale(matrix),style,Charge,CountPoint,quadrantCircles:state.QuadrantRoundStrokes).Select(c=>c.Select(matrix.Transform).ToList()).ToList());
                });
                state.TextPaths.Add(graphic,paths);if(stroke)state.TextStrokes.Add(graphic,strokes);
            }
            for(var i=0;i<paths.Count;i++)
            {
                // Pinned AWT renderChar paints each glyph's stroke before its fill.
                // Glyph size/HScale precede the millimetre pen, then the object CTM.
                if(stroke)Fill(ToDevice(state.TextStrokes[graphic][i]),boundary,clip,style.Stroke,OpacityMath.Product(style.Stroke.Alpha,style.Alpha),false);
                if(fill)Fill(ToDevice(paths[i]),boundary,clip,style.Fill,OpacityMath.Product(style.Fill.Alpha,style.Alpha),false);
            }
        }
        private void GlyphOutlines(ResourceCatalog resources,XElement xml,Action<GlyphOutline,Func<Point,Point>> paint)
        {
            var size=OfdXml.ParseNumber(xml.RequireAttribute("Size"));if(size<=0)throw new InvalidDataException("Invalid text size.");
            var horizontal=xml.Attribute("HScale")is{}hs?OfdXml.ParseNumber(hs.Value):1;if(horizontal<1e-6||horizontal>100)throw new NotSupportedException("Preview horizontal scale outside1e-6..100.");
            var direction=TextOrientation.Parse((string?)xml.Attribute("CharDirection"));_=TextOrientation.ParseReading((string?)xml.Attribute("ReadDirection"));
            var id=OfdId.Parse(xml.RequireAttribute("Font"));var font=resources.ResolveEmbeddedFont(id).Font;
            if(!state.Fonts.Contains(font)){if(state.Fonts.Count>=32)throw new InvalidDataException("Page font limit exceeded.");if(font.DataLength>64*1024*1024-state.FontBytes)throw new InvalidDataException("Page font byte limit exceeded.");state.FontBytes+=font.DataLength;state.Fonts.Add(font);}
            var glyphs=new List<(Rune Rune,int Start,int Length,double X,double Y,int CodeStart,bool AutomaticX)>();int offset=0;double originX=0,originY=0;
            foreach(var code in xml.Elements(OfdXml.Namespace+"TextCode"))
            {
                Charge();Check(code,"X Y DeltaX DeltaY","");if(code.Value.Length>32768)throw new InvalidDataException("TextCode UTF16 limit exceeded.");if(code.HasElements)throw new NotSupportedException("Nested TextCode content is unsupported.");
                if(code.Attribute("X")is{}cx)originX=OfdXml.ParseNumber(cx.Value);if(code.Attribute("Y")is{}cy)originY=OfdXml.ParseNumber(cy.Value);
                var runes=code.Value.EnumerateRunes().ToArray();if(glyphs.Count+runes.Length>16384)throw new InvalidDataException("Text glyph limit exceeded.");
                var dx=Deltas((string?)code.Attribute("DeltaX"),runes.Length);var dy=Deltas((string?)code.Attribute("DeltaY"),runes.Length);double x=originX,y=originY;
                var codeStart=glyphs.Count;var automaticX=state.TextAdvances==TextAdvanceMode.FontMetrics&&string.IsNullOrWhiteSpace((string?)code.Attribute("DeltaX"));
                for(var i=0;i<runes.Length;i++){glyphs.Add((runes[i],offset,runes[i].Utf16SequenceLength,x,y,codeStart,automaticX));offset+=runes[i].Utf16SequenceLength;if(i+1<runes.Length){x+=dx[i];y+=dy[i];}}
            }
            var maps=TextGlyphMappings.Read(xml,font.GlyphCount,Charge);
            var outputs=0;
            void PaintGlyph(ushort gid,double x,double y)
            {
                if(++outputs>16384)throw new InvalidDataException("Expanded text output glyph limit exceeded.");
                Charge();
                if(!state.Outlines.TryGetValue((font,gid),out var outline))
                {
                    if(state.Outlines.Count>=4096)throw new InvalidDataException("Page unique glyph limit exceeded.");
                    outline=font.GetOutline(gid);Charge(outline.DecodingWork);state.OutlineCommands+=outline.Commands.Count;
                    if(state.OutlineCommands>200000)throw new InvalidDataException("Page cached outline limit exceeded.");state.Outlines.Add((font,gid),outline);
                }
                if(outline.Commands.Count==0)return;
                var scale=size/font.UnitsPerEm;
                if(direction==0)paint(outline,p=>new(x+p.X*scale*horizontal,y-p.Y*scale));
                else {var glyphMatrix=TextOrientation.GlyphMatrix(direction,scale,horizontal,new(x,y));paint(outline,glyphMatrix.Transform);}
            }
            var used=new HashSet<int>();var previousCode=-1;var outputOrdinal=0;var automaticPosition=0d;ushort previousGlyph=0;
            for(var i=0;i<glyphs.Count;i++)
            {
                var g=glyphs[i];var gid=font.GetGlyphId(g.Rune.Value);
                if(maps.TryGetValue(g.Start,out var map))
                {
                    used.Add(g.Start);var end=g.Start+map.Length;gid=map.Glyph;
                    while(i+1<glyphs.Count&&glyphs[i+1].Start<end){if(maps.ContainsKey(glyphs[i+1].Start))throw new InvalidDataException("Overlapping CGTransforms.");i++;}
                    if(glyphs[i].Start+glyphs[i].Length!=end)throw new InvalidDataException("CGTransform splits a Unicode scalar.");
                    if(map.Expansion is{}expansion)
                    {
                        if(direction!=0||TextOrientation.ParseReading((string?)xml.Attribute("ReadDirection"))!=0)throw new NotSupportedException("Expanded scalar requires horizontal directions.");
                        map.ExpansionAdvance(id=>font.GetGlyphMetrics(id).AdvanceWidth*(size/font.UnitsPerEm)*horizontal,Charge);
                        for(var k=0;k<expansion.Count;k++){var clusterOffset=map.ExpansionOffsets![k];var px=g.X+clusterOffset.X;var py=g.Y+clusterOffset.Y;if(!double.IsFinite(px)||!double.IsFinite(py)||Math.Abs(px)>1e9||Math.Abs(py)>1e9)throw new InvalidDataException("Expanded glyph coordinate exceeds budget.");PaintGlyph(expansion[k],px,py);}continue;
                    }
                }
                else if(gid==0)throw new NotSupportedException($"Embedded font has no glyph for U+{g.Rune.Value:X}.");
                if(g.CodeStart!=previousCode){previousCode=g.CodeStart;outputOrdinal=0;automaticPosition=g.X;}
                if(g.AutomaticX&&outputOrdinal>0)
                {
                    // Pinned AWTMaker estimates missing X gaps from the preceding
                    // output glyph's hmtx width; HScale affects ink, not this step.
                    Charge();var advance=font.GetGlyphMetrics(previousGlyph).AdvanceWidth;var step=advance==0?size:advance/(double)font.UnitsPerEm*size;var next=automaticPosition+step;
                    if(!double.IsFinite(next)||Math.Abs(next)>1e9||step<=0||next<=automaticPosition)throw new InvalidDataException("Automatic text X advance did not remain bounded and distinct.");automaticPosition=next;
                }
                // Empty outlines still consume an output position.
                var position=glyphs[g.CodeStart+outputOrdinal++];
                var placedX=g.AutomaticX?automaticPosition:position.X;previousGlyph=gid;
                PaintGlyph(gid,placedX,position.Y);
            }
            if(used.Count!=maps.Count)throw new InvalidDataException("CGTransform position is not a scalar boundary.");
        }
        private static double[] Deltas(string? text,int count)
        {
            var result=new List<double>();if(text!=null)
            {
                var tokens=text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);if(tokens.Length>32768)throw new InvalidDataException("Text delta limit exceeded.");
                for(var i=0;i<tokens.Length;i++)
                {
                    var repeat=1;if(tokens[i]=="g"){if(i+2>=tokens.Length||!int.TryParse(tokens[++i],out repeat)||repeat<1||repeat>16384)throw new InvalidDataException("Invalid repeated text delta.");i++;}
                    var value=OfdXml.ParseNumber(tokens[i]);if(result.Count+repeat>16384)throw new InvalidDataException("Text delta expansion limit exceeded.");for(var j=0;j<repeat;j++)result.Add(value);
                }
            }
            while(result.Count<Math.Max(0,count-1))result.Add(result.Count==0?0:result[^1]);return result.ToArray();
        }
        private List<List<Point>> Flatten(IEnumerable<OutlineCommand>commands,Func<Point,Point>transform,Func<Point,Point>? metric=null)
        {
            var contours=new List<List<Point>>();List<Point>? current=null;Point position=default,start=default;
            void Add(Point p){CountPoint();if(metric!=null)_=metric(p);current!.Add(p);}
            Point Metric(Point p)=>metric==null?p:metric(p);
            void Quad(Point a,Point b,Point c,int depth){if(depth>16)throw new InvalidDataException("Curve flattening depth exceeded.");if(Distance(Metric(b),Metric(a),Metric(c))<=0.15){Add(c);return;}var ab=Mid(a,b);var bc=Mid(b,c);var m=Mid(ab,bc);Quad(a,ab,m,depth+1);Quad(m,bc,c,depth+1);}
            void Cubic(Point a,Point b,Point c,Point d,int depth){if(depth>16)throw new InvalidDataException("Curve flattening depth exceeded.");if(Math.Max(Distance(Metric(b),Metric(a),Metric(d)),Distance(Metric(c),Metric(a),Metric(d)))<=0.15){Add(d);return;}var ab=Mid(a,b);var bc=Mid(b,c);var cd=Mid(c,d);var x=Mid(ab,bc);var y=Mid(bc,cd);var m=Mid(x,y);Cubic(a,ab,x,m,depth+1);Cubic(m,y,cd,d,depth+1);}
            foreach(var cmd in commands)
            {
                Charge();var v=cmd.Values;Point P(int i)=>transform(new(v[i],v[i+1]));
                if(cmd.Operator=='M'){current=[];contours.Add(current);position=start=P(0);Add(position);continue;}
                if(current==null)throw new InvalidDataException("Drawing path lacks moveto.");
                switch(cmd.Operator){case 'L':position=P(0);Add(position);break;case 'Q':var q=P(2);Quad(position,P(0),q,0);position=q;break;case 'B':var b=P(4);Cubic(position,P(0),P(2),b,0);position=b;break;case 'C':if(position!=start)Add(start);position=start;break;default:throw new NotSupportedException($"Drawing path command {cmd.Operator} is unsupported.");}
            }
            return contours;
        }
        private static Point Mid(Point a,Point b)=>new((a.X+b.X)/2,(a.Y+b.Y)/2);
        private static double Distance(Point p,Point a,Point b){var dx=b.X-a.X;var dy=b.Y-a.Y;var n=dx*dx+dy*dy;if(n==0)return Math.Sqrt((p.X-a.X)*(p.X-a.X)+(p.Y-a.Y)*(p.Y-a.Y));var t=Math.Clamp(((p.X-a.X)*dx+(p.Y-a.Y)*dy)/n,0,1);return Math.Sqrt(Math.Pow(p.X-a.X-t*dx,2)+Math.Pow(p.Y-a.Y-t*dy,2));}
        private void Fill(List<List<Point>>contours,Box boundary,uint[]?clip,Rgba color,int opacity,bool evenOdd,ResolvedAxialShading? axial=null,AffineMatrix matrix=default,ResolvedRadialShading? radial=null,ResolvedTilingPattern? pattern=null,GraphicObject? owner=null)
        {
            var determinant=matrix.A*matrix.D-matrix.B*matrix.C;
            if((axial!=null||radial!=null||pattern!=null)&&(!double.IsFinite(determinant)||Math.Abs(determinant)<1e-12))throw new NotSupportedException("Axial paint requires a stable invertible object CTM.");
            ExactPatternSampler? exact=null;
            if(pattern!=null)
            {
                if(!state.Patterns.TryGetValue((owner!,pattern),out exact))
                {
                    exact=new(pattern.Definition,owner!,state.Box,state.ApplicationBox,fullWidth,fullHeight,state.Charge,density);
                    if(exact.StorageBytes>4*1024*1024-state.ExactGeometryBytes)throw new InvalidDataException("Exact pattern retained geometry exceeds4MiB.");
                    state.ExactGeometryBytes+=exact.StorageBytes;state.Patterns.Add((owner!,pattern),exact);
                }
            }
            if(exact?.HasJointCoverage==true)
            {
                var x0=Math.Max(0,exact.Left-left*Samples);var x1=Math.Min(w,exact.Right-left*Samples);var y0=Math.Max(0,exact.Top-top*Samples);var y1=Math.Min(h,exact.Bottom-top*Samples);
                for(var y=y0;y<y1;y++)for(var x=x0;x<x1;x++){Charge();if(exact.Contains(x+left*Samples,y+top*Samples))BlendContinuous(x,y,pattern!.Ink.Red,pattern.Ink.Green,pattern.Ink.Blue,opacity);}return;
            }
            Scan(contours,evenOdd,(y,first,last)=>
            {
                Covered(clip,y,first,last,(a,b)=>{Charge((long)(b-a)*(1+(clip==null?0:1)));for(var x=a;x<b;x++)if(Inside(x,y,boundary,null))
                {
                    if(exact!=null){Charge();if(exact.Contains(x+left*Samples,y+top*Samples))BlendContinuous(x,y,pattern!.Ink.Red,pattern.Ink.Green,pattern.Ink.Blue,opacity);continue;}
                    if(axial==null&&radial==null&&pattern==null){Blend(x,y,color,opacity);continue;}
                    Charge(pattern!=null?6+pattern.Definition.Edges:(radial==null?3:8)+(axial?.Ramp!=null||radial?.Ramp!=null?4:0));var point=World(x,y);var px=point.X-matrix.E;var py=point.Y-matrix.F;var local=new Point((matrix.D*px-matrix.C*py)/determinant,(-matrix.B*px+matrix.A*py)/determinant);
                    double red,green,blue;var painted=pattern!=null?pattern.Sample(local,out red,out green,out blue):axial!=null?axial.Sample(local,out red,out green,out blue):radial!.Sample(local,out red,out green,out blue);if(painted)BlendContinuous(x,y,red,green,blue,opacity);
                }});
            });
        }
        private void Scan(List<List<Point>>contours,bool evenOdd,Action<int,int,int> paint)
        {
            var points=contours.SelectMany(c=>c).ToArray();if(points.Length==0)return;
            var rowStart=(int)Math.Clamp(Math.Ceiling(points.Min(p=>p.Y)-0.5),0,h);var rowEnd=(int)Math.Clamp(Math.Ceiling(points.Max(p=>p.Y)-0.5),0,h);
            if(rowEnd<=rowStart)return;Charge(rowEnd-rowStart);
            var rows=new List<(double X,int Winding)>[rowEnd-rowStart];
            foreach(var contour in contours)
                for(var i=0;i<contour.Count;i++)
                {
                    var a=contour[i];var b=contour[(i+1)%contour.Count];if(a.Y==b.Y)continue;
                    var first=(int)Math.Clamp(Math.Ceiling(Math.Min(a.Y,b.Y)-0.5),0,h);var last=(int)Math.Clamp(Math.Ceiling(Math.Max(a.Y,b.Y)-0.5),0,h);Charge(last-first);state.Intersections+=last-first;if(state.Intersections>2000000)throw new InvalidDataException("Page scan intersection limit exceeded.");
                    for(var y=first;y<last;y++){var x=a.X+(y+0.5-a.Y)*(b.X-a.X)/(b.Y-a.Y);(rows[y-rowStart]??=[]).Add((x,b.Y>a.Y?1:-1));}
                }
            for(var y=rowStart;y<rowEnd;y++)
            {
                var row=rows[y-rowStart];if(row==null)continue;Charge((long)row.Count*(1+(int)Math.Log2(row.Count+1)));row.Sort((a,b)=>a.X.CompareTo(b.X));int winding=0;double previous=0;
                foreach(var hit in row)
                {
                    if(evenOdd?winding%2!=0:winding!=0)
                    {
                        var first=(int)Math.Clamp(Math.Ceiling(previous-0.5),0,w);var last=(int)Math.Clamp(Math.Ceiling(hit.X-0.5),0,w);if(last>first)paint(y,first,last);
                    }
                    winding+=evenOdd?1:hit.Winding;previous=hit.X;
                }
            }
        }
        private bool Inside(int x,int y,Box boundary,uint[]?clip){var p=World(x,y);return p.X>=boundary.X&&p.Y>=boundary.Y&&p.X<=boundary.X+boundary.Width&&p.Y<=boundary.Y+boundary.Height&&(state.ApplicationBox is not{}app||p.X>=app.X&&p.Y>=app.Y&&p.X<=app.X+app.Width&&p.Y<=app.Y+app.Height)&&(clip==null||(clip[(y*w+x)>>5]&(1u<<((y*w+x)&31)))!=0);}
        private void Blend(int x,int y,Rgba color,int product)
        {
            if(product==0)return;var at=(y*w+x)*3;
            if(product==OpacityMath.ProductScale){pixels[at]=color.Red;pixels[at+1]=color.Green;pixels[at+2]=color.Blue;return;}
            var alpha=OpacityMath.Normalize(product);pixels[at]+=(color.Red-pixels[at])*alpha;pixels[at+1]+=(color.Green-pixels[at+1])*alpha;pixels[at+2]+=(color.Blue-pixels[at+2])*alpha;
        }
        private void BlendContinuous(int x,int y,double red,double green,double blue,int product)
        {
            if(product==0)return;var at=(y*w+x)*3;var alpha=OpacityMath.Normalize(product);
            pixels[at]+=(red-pixels[at])*alpha;pixels[at+1]+=(green-pixels[at+1])*alpha;pixels[at+2]+=(blue-pixels[at+2])*alpha;
        }
        private PngImage LoadObjectImage(ResourceCatalog resources,GraphicObject graphic)
        {
            var id=graphic.SelectImageResource(state.ImageSources);
            if(graphic.ImageMask is not{}mask)return LoadImage(resources,id);
            var media=resources.GetMedia(id);var mm=resources.GetMedia(mask);
            if(!media.Type.Equals("Image",StringComparison.OrdinalIgnoreCase)||!mm.Type.Equals("Image",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("ImageMask requires two image resources.");
            var format=Ofdrw.Imaging.EncodedImageFormat.Normalize(media.Format);var mf=Ofdrw.Imaging.EncodedImageFormat.Normalize(mm.Format);Ofdrw.Imaging.EncodedImageFormat.Validate(mf,"PNG");
            var key=(resources.Get(id).DataPath??throw new InvalidDataException("Masked image has no data."),resources.Get(mask).DataPath??throw new InvalidDataException("ImageMask has no data."));
            if(state.MaskedImages.TryGetValue(key,out var old)){Ofdrw.Imaging.EncodedImageFormat.Validate(format,old.Format);return old.Image;}
            if(state.MaskedImages.Count>=256)throw new InvalidDataException("Native masked-image pair limit exceeded.");
            var remaining=(int)Math.Min(4*1024*1024,(8*1024*1024-state.ImagePixels)/3);if(remaining<=0)throw new InvalidDataException("Native masked-image pixel budget exhausted.");
            var sourceLength=state.Reader.GetPartLength(key.Item1);var maskLength=state.Reader.GetPartLength(key.Item2);
            if(sourceLength>16*1024*1024||maskLength>16*1024*1024)throw new InvalidDataException("Native ImageMask encoded part limit exceeded before read.");
            if(8*(sourceLength+maskLength)>64*1024*1024-state.Work)throw new InvalidDataException("Native ImageMask input work exceeded before read.");
            var value=Ofdrw.Imaging.BinaryImageMaskDecoder.Decode(state.Reader.ReadPart(key.Item1,16*1024*1024),state.Reader.ReadPart(key.Item2,16*1024*1024),new(MaxPixels:remaining,MaxWork:64*1024*1024-state.Work));
            Ofdrw.Imaging.EncodedImageFormat.Validate(format,value.SourceFormat);Charge(value.WorkUnits);state.ImagePixels+=value.DecodedPixels;var result=new PngImage(value.Image.Width,value.Image.Height,value.Image.Rgba);state.MaskedImages.Add(key,(result,value.SourceFormat));return result;
        }
        private PngImage LoadImage(ResourceCatalog resources,OfdId id)
        {
            var media=resources.GetMedia(id);if(!string.Equals(media.Type,"Image",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Resource is not an image.");var path=resources.Get(id).DataPath??throw new InvalidDataException("Image has no binary data.");
            var format=Ofdrw.Imaging.EncodedImageFormat.Normalize(media.Format);
            if(state.Images.TryGetValue(path,out var cached))
            {
                Ofdrw.Imaging.EncodedImageFormat.Validate(format,cached.Format);
                return cached.Image;
            }
            var bytes=resources.ReadImageData(id);Charge(bytes.Length*8L);PngImage image;
            var actual=Ofdrw.Imaging.EncodedImageFormat.Detect(bytes);Ofdrw.Imaging.EncodedImageFormat.Validate(format,actual);
            if(actual=="JPEG"){var decoded=Ofdrw.Imaging.JpegDecoder.Decode(bytes,new(MaxPixels:4*1024*1024,MaxWork:64*1024*1024-state.Work));Charge(decoded.WorkUnits);image=new(decoded.Width,decoded.Height,decoded.Rgba);}
            else if(actual=="BMP"){var decoded=Ofdrw.Imaging.BmpDecoder.Decode(bytes,new(MaxWork:64*1024*1024-state.Work));Charge(decoded.WorkUnits);image=new(decoded.Width,decoded.Height,decoded.Rgba);}
            else if(actual=="GIF"){var decoded=Ofdrw.Imaging.GifDecoder.Decode(bytes,new(MaxWork:64*1024*1024-state.Work));Charge(decoded.WorkUnits);image=new(decoded.Width,decoded.Height,decoded.Rgba);}
            else if(actual=="TIFF"){var decoded=Ofdrw.Imaging.TiffDecoder.Decode(bytes,new(MaxWork:64*1024*1024-state.Work));Charge(decoded.WorkUnits);image=new(decoded.Width,decoded.Height,decoded.Rgba);}
            else if(actual is "JP2" or "J2K"){var decoded=Ofdrw.Imaging.Jpeg2000Decoder.Decode(bytes,new(MaxWork:64*1024*1024-state.Work));Charge(decoded.WorkUnits);image=new(decoded.Width,decoded.Height,decoded.Rgba);}
            else if(actual=="JB2"){var decoded=Ofdrw.Imaging.Jbig2Decoder.Decode(bytes,new(MaxWork:64*1024*1024-state.Work));Charge(decoded.WorkUnits);image=new(decoded.Width,decoded.Height,decoded.Rgba);}
            else image=PngImage.Decode(bytes);
            state.ImagePixels+=(long)image.Width*image.Height;
            if(state.ImagePixels>8*1024*1024)throw new InvalidDataException("Page image pixel limit exceeded.");state.Images.Add(path,(image,actual));return image;
        }
        private void Image(PngImage image,AffineMatrix matrix,Box boundary,uint[]?clip,byte alpha)
        {
            var determinant=matrix.A*matrix.D-matrix.B*matrix.C;if(determinant==0)return;
            var corners=new[]{new Point(0,0),new Point(1,0),new Point(1,1),new Point(0,1)}.Select(p=>Device(matrix.Transform(p))).ToArray();
            var x0=(int)Math.Clamp(Math.Floor(corners.Min(p=>p.X)),0,w);var x1=(int)Math.Clamp(Math.Ceiling(corners.Max(p=>p.X)),0,w);var y0=(int)Math.Clamp(Math.Floor(corners.Min(p=>p.Y)),0,h);var y1=(int)Math.Clamp(Math.Ceiling(corners.Max(p=>p.Y)),0,h);
            for(var y=y0;y<y1;y++)Covered(clip,y,x0,x1,(a,b)=>
            {
                Charge((long)(b-a)*(1+(clip==null?0:1)));
                for(var x=a;x<b;x++)
                {
                    if(!Inside(x,y,boundary,null))continue;var point=World(x,y);var px=point.X-matrix.E;var py=point.Y-matrix.F;var u=(matrix.D*px-matrix.C*py)/determinant;var v=(-matrix.B*px+matrix.A*py)/determinant;if(u<0||u>=1||v<0||v>=1)continue;
                    var at=((int)(v*image.Height)*image.Width+(int)(u*image.Width))*4;Blend(x,y,new(image.Rgba[at],image.Rgba[at+1],image.Rgba[at+2]),OpacityMath.Product(image.Rgba[at+3],alpha));
                }
            });
        }
    }
}
