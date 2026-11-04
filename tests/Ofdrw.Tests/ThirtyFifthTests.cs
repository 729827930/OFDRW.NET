using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class ThirtyFifthTests
{
    internal static readonly DateOnly Date=new(2026,10,29);
    private static readonly PathData Rect=PathData.Parse("M 0 0 L 15 0 L 15 10 L 0 10 C");
    internal static readonly (string Name,Action Run)[] Cases=
    [
        ("typed drawing parameters preserve missing fields whole colors and explicit empty dash",Typed),
        ("Composite document Layer Relative styles reach children with nearest field precedence",Inherited),
        ("transparent resource groups retain layer scope while image alpha ignores pen colors",Groups),
        ("style color values indices GRAY and palettes retain bit depth alpha and context",Colors),
        ("style raw model effective and palette caches reuse immutable snapshots across aliases",Caches),
        ("style Relative cycles missing wrong kind foreign and hidden fields refuse with cached failure",Failures),
        ("style definition traversal depth retention and public return limits precede cloning",Budgets),
        ("Composite host layer styles admit page-only closure and still refuse shadowed references",Scope),
        ("style-backed templates merged and rotated pages preserve resources ordered Unicode and annotations",Edited),
        ("solid-style real CJK grouped vector annotation attachment navigation fixture",Fixtures)
    ];
    private static OfdReader Open(OfdPackageBuilder package,ResourceLimits? limits=null)
    {using var m=new MemoryStream();package.Write(m);m.Position=0;return OfdReader.Open(m,resourceLimits:limits);}
    private static OfdPackageBuilder Copy(OfdReader r,Action<string,XDocument>? edit=null)
    {var pack=new OfdPackageBuilder();foreach(var path in r.Parts){if(path.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(path);edit?.Invoke(path,x);pack.AddXml(path,x);}else pack.AddPart(path,r.ReadPart(path));}return pack;}
    private static FixedDocumentBuilder Document(bool cjk)
    {
        var d=new FixedDocumentBuilder(new("b1a673b761004f73909a17ec7e25ad35",Title:"Styles 中文",CreationDate:Date),new(0,0,140,130));
        OfdId? font=cjk?d.AddEmbeddedFont("OFL Layout CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"))):null;
        var gray=d.AddColorSpace(new(DeviceColorSpace.GRAY,4));var palette=d.AddColorSpace(new(DeviceColorSpace.RGB,16,[[65535,0,0],[0,0,65535]]));var green=d.AddColorSpace(new(DeviceColorSpace.RGB,2));
        var root=d.AddDrawingParameter(new(LineWidth:1.5,FillColor:new([5],colorSpace:gray),Cap:"Round",Join:"Bevel",DashPattern:[2,1],DashOffset:.5,MiterLimit:5));
        var layer=d.AddDrawingParameter(new(StrokeColor:new(index:0,colorSpace:palette),Relative:root));
        var own=d.AddDrawingParameter(new(FillColor:new(index:1,colorSpace:palette,alpha:128)));
        var parent=d.AddDrawingParameter(new(LineWidth:.7,StrokeColor:new([0,3,0],colorSpace:green),Cap:"Square",DashPattern:[4,2]));var child=d.AddDrawingParameter(new(Relative:parent,DashPattern:[]));
        var page2=d.AddDrawingParameter(new(LineWidth:.8,FillColor:new([200,90,30]),StrokeColor:new([30,40,50])));
        var image=d.AddRgbImage(2,1,[230,30,40,30,100,220]);
        var unit=d.AddComposite(100,30,b=>b.AddBlock(g=>
        {
            g.AddPath(Rect,new(0,0,15,10),stroke:true,fill:true);
            g.AddPath(Rect,new(25,0,15,10),stroke:true,fill:true,style:new(DrawParameter:own));
            g.AddBlock(n=>{n.AddPath(Rect,new(50,0,15,10),stroke:true,fill:true,style:new(DrawParameter:child));n.AddPath(Rect,new(75,0,15,10),stroke:true,fill:true,style:new(DrawParameter:child,LineWidth:.4,FillColor:new([20,160,80],alpha:200),Alpha:128));});
            g.AddImage(image,new(0,18,20,8));if(font is{}f)g.AddText("中文测试",new(30,15,40,12),f,4,x:1,y:8);
        }));
        var t=d.AddTemplate("Independent pen",new(0,0,140,130));t.SetDrawingParameters(page2).AddComposite(unit,new(10,55,110,40));
        d.AddPage().SetDrawingParameters(layer).UseTemplate(t.Id).AddBlock(b=>b.AddComposite(unit,new(10,10,110,40)));
        d.AddPage().SetDrawingParameters(page2).AddComposite(unit,new(25,10,40,110),new(Transform:new(0,1,-1,0,30,0)));
        return d;
    }
    private static OfdReader Source(bool cjk=false)=>Open(Document(cjk).BuildPackage());
    private static SceneLayer Body(OfdReader r,int page=1)=>r.GetRenderableSequence(page).First(s=>!s.IsTemplate&&!s.IsAnnotation);
    private static void Typed()
    {
        var a=DrawingParameterDefinition.Parse(OfdXml.Element("DrawParam",new XAttribute("ID",1),new XAttribute("DashPattern",""),OfdXml.Element("FillColor",new XAttribute("Alpha",37))));Equal(null,a.LineWidth);Equal(0,a.DashPattern!.Count);Equal(new Rgba(0,0,0,37),a.FillColor!.Resolve(new()));
        Equal(0,DrawingParameterDefinition.Parse(a.ToXml(new(2))).DashPattern!.Count);
        ThrowsAny(()=>DrawingParameterDefinition.Parse(OfdXml.Element("DrawParam",new XAttribute("ID",1),new XAttribute("Alpha",128))));ThrowsAny(()=>DrawingParameterDefinition.ParseDashPattern(string.Join(' ',Enumerable.Repeat("1",257))));
    }
    private static void Inherited()
    {
        using var r=Source();var b=Body(r);var styles=b.Layer.Objects.Select(o=>b.ResolveStyle(o)).ToArray();Equal(5,styles.Length);
        Equal(new Rgba(85,85,85),styles[0].Fill);Equal(new Rgba(255,0,0),styles[0].Stroke);Equal(1.5,styles[0].LineWidth);Equal("Round",styles[0].Cap);
        Equal(new Rgba(0,0,255,128),styles[1].Fill);Equal(1.5,styles[1].LineWidth);Equal(new Rgba(255,0,0),styles[1].Stroke);
        Equal(.7,styles[2].LineWidth);Equal("Square",styles[2].Cap);Equal(0,styles[2].DashPattern.Count);Equal(new Rgba(85,85,85),styles[2].Fill);Equal(new Rgba(0,255,0),styles[2].Stroke);
        Equal(.4,styles[3].LineWidth);Equal(new Rgba(20,160,80,200),styles[3].Fill);Equal((byte)128,styles[3].Alpha);
    }
    private static void Groups()
    {
        using var r=Source();using var flat=Open(Copy(r,(_,x)=>{foreach(var g in x.Descendants(OfdXml.Namespace+"PageBlock").Reverse().ToArray())g.ReplaceWith(g.Elements().ToArray());}));Equal(true,PdfExporter.Build(r).SequenceEqual(PdfExporter.Build(flat)));Equal(true,PageRasterizer.Render(r,1,420,390).SequenceEqual(PageRasterizer.Render(flat,1,420,390)));
        var template=r.GetRenderableSequence(1).First(s=>s.IsTemplate);Equal(new Rgba(200,90,30),template.ResolveStyle(template.Layer.Objects[0]).Fill);Equal((byte)255,Body(r).ResolveStyle(Body(r).Layer.Objects.Last()).Alpha);
    }
    private static void Colors()
    {
        using var r=Source();var gray16=new ColorSpaceDefinition(DeviceColorSpace.GRAY,16);Equal(new Rgba(128,128,128,37),new OfdColor([32768],alpha:37).Resolve(gray16));var palette=new ColorSpaceDefinition(DeviceColorSpace.RGB,2,[[3,0,0],[0,0,3]]);Equal(new Rgba(0,255,0),new OfdColor([0,3,0],index:1).Resolve(palette));
        Equal(new Rgba(0,0,255),new OfdColor(index:1).Resolve(palette));ThrowsAny(()=>new OfdColor(index:2).Resolve(palette));ThrowsAny(()=>new OfdColor([65536]).Resolve(gray16));ThrowsAny(()=>new OfdColor([0,0,0,0]).Resolve(new(DeviceColorSpace.CMYK)));Equal(new Rgba(255,255,255),new OfdColor([0,0,0,0]).Resolve(new(DeviceColorSpace.CMYK),true));ThrowsAny(()=>new OfdColor([0,0,0]).Resolve(new(profile:"profile.icc")));
        var d=new FixedDocumentBuilder();var cs=d.AddColorSpace(new(DeviceColorSpace.RGB,4));var pen=d.AddDrawingParameter(new(FillColor:new([15,15,15])));d.AddPage().AddPath(Rect,new(0,0,15,10),stroke:false,fill:true,style:new(DrawParameter:pen));using var context=Open(d.BuildPackage());var graphic=context.GetPage(1).Objects[0];Equal(new Rgba(255,255,255),context.GetResources().ResolveStyle(graphic,defaultColorSpace:cs).Fill);Equal(new Rgba(15,15,15),context.GetResources().ResolveStyle(graphic).Fill);

    }
    private static void Caches()
    {
        using var r=Source();var b=Body(r);foreach(var o in b.Layer.Objects)_=b.ResolveStyle(o);var usage=r.StyleUsage;for(var n=0;n<100;n++)foreach(var o in b.Layer.Objects)_=b.ResolveStyle(o);Equal(usage,r.StyleUsage);
        var catalog=r.GetResources();var pen=b.Layer.DrawParameter!.Value;var copy=catalog.ResolveDrawingParameters(pen);copy.RemoveAttributes();Equal("Round",(string?)catalog.ResolveDrawingParameters(pen).Attribute("Cap"));var cs=catalog.Resources.First(v=>v.Descriptor.Kind==ResourceKind.ColorSpace).Descriptor.Id;Equal(true,ReferenceEquals(catalog.GetColorSpace(cs),catalog.GetColorSpace(cs)));
        using var aliases=Open(Copy(r,(p,x)=>{if(p=="OFD.xml")for(var i=1;i<64;i++)x.Root!.Add(new XElement(x.Root.Elements().First()));}));var first=aliases.GetResources();for(var i=1;i<64;i++)Equal(true,ReferenceEquals(first,aliases.GetResources(i)));
    }
    private static void Failures()
    {
        using var r=Source();var pen=Body(r).Layer.DrawParameter!.Value;
        foreach(var kind in new[]{"cycle","missing","wrong","foreign","unknown","dash"})
        {
            using var bad=Open(Copy(r,(_,x)=>{var p=x.Descendants(OfdXml.Namespace+"DrawParam").FirstOrDefault(e=>e.Attribute("ID")?.Value==pen.ToString());if(p==null)return;
                if(kind=="cycle")p.SetAttributeValue("Relative",pen);else if(kind=="missing")p.SetAttributeValue("Relative",999999);else if(kind=="wrong")p.SetAttributeValue("Relative",r.GetResources().Resources.First(v=>v.Descriptor.Kind==ResourceKind.ColorSpace).Descriptor.Id);else if(kind=="foreign")p.SetAttributeValue(XName.Get("LineWidth","urn:unknown"),1);else if(kind=="unknown")p.SetAttributeValue("Alpha",128);else p.SetAttributeValue("DashPattern",string.Join(' ',Enumerable.Repeat("1",257)));}));
            var first=Error(()=>bad.GetResources().ResolveDrawingParameters(pen));var usage=bad.StyleUsage;var second=Error(()=>bad.GetResources().ResolveDrawingParameters(pen));Equal(true,ReferenceEquals(first,second));Equal(usage,bad.StyleUsage);ThrowsAny(()=>bad.GetRenderableSequence(1));
        }
        var empty=new FixedDocumentBuilder();var emptyPen=empty.AddDrawingParameters(lineWidth:1);var unit=empty.AddComposite(10,10,_=>{});empty.AddPage().SetDrawingParameters(emptyPen).AddComposite(unit,new(0,0,10,10),new(Visible:false));using var emptyBase=Open(empty.BuildPackage());using var hidden=Open(Copy(emptyBase,(_,x)=>{foreach(var dp in x.Descendants(OfdXml.Namespace+"DrawParam"))dp.SetAttributeValue("Alpha",128);}));ThrowsAny(()=>hidden.GetRenderableSequence(1));
    }
    private static void Budgets()
    {
        using var r=Source();var pen=Body(r).Layer.DrawParameter!.Value;
        foreach(var styles in new[]{new StyleLimits(MaxDefinitions:1),new(MaxResolvedParameters:1,MaxDepth:1),new(MaxReferenceVisits:1),new(MaxXmlNodes:1),new(MaxCharacters:1),new(MaxReturnedNodes:1),new(MaxReturnedCharacters:1)})
        {using var limited=Open(Copy(r),new ResourceLimits{Styles=styles});ThrowsAny(()=>limited.GetResources().ResolveDrawingParameters(pen));}
        using var shared=Open(Copy(r),new ResourceLimits{Styles=new(MaxResolvedParameters:1)});_=shared.GetResources().ResolveDrawingParameters(pen);var other=r.GetResources().Resources.First(v=>v.Descriptor.Kind==ResourceKind.DrawParam&&v.Descriptor.Id!=pen).Descriptor.Id;ThrowsAny(()=>shared.GetResources().ResolveDrawingParameters(other));
        var deep=new FixedDocumentBuilder();var current=deep.AddDrawingParameters(lineWidth:.5);for(var i=1;i<128;i++)current=deep.AddDrawingParameters(relative:current);var valid=current;var invalid=deep.AddDrawingParameters(relative:current);deep.AddPage();using var depth=Open(deep.BuildPackage());Equal("0.5",(string?)depth.GetResources().ResolveDrawingParameters(valid).Attribute("LineWidth"));ThrowsAny(()=>depth.GetResources().ResolveDrawingParameters(invalid));
    }
    private static void Scope()
    {
        // Plain page resources already support shadowing. Their shared child
        // descriptor must resolve Relative against each catalog, not a global ID cache.
        var d=new FixedDocumentBuilder();var parent=d.AddDrawingParameters(lineWidth:.8,fillColor:new(220,30,40));var child=d.AddDrawingParameters(relative:parent);
        for(var i=0;i<2;i++)d.AddPage().AddPath(Rect,new(0,0,15,10),stroke:false,fill:true,style:new(DrawParameter:child));
        using var original=Open(d.BuildPackage());var scoped=Copy(original,(p,x)=>{if(p==original.GetPagePath(2))x.Root!.Add(OfdXml.Element("PageRes","../../Local.xml"));});
        scoped.AddXml("Doc_0/Local.xml",OfdXml.Document(OfdXml.Element("Res",OfdXml.Element("DrawParams",new DrawingParameterDefinition(LineWidth:2,FillColor:new([30,60,210])).ToXml(parent)))));
        using var plain=Open(scoped);var p1=Body(plain,1);var p2=Body(plain,2);Equal(.8,p1.ResolveStyle(p1.Layer.Objects[0]).LineWidth);Equal(2d,p2.ResolveStyle(p2.Layer.Objects[0]).LineWidth);Equal(new Rgba(220,30,40),p1.ResolveStyle(p1.Layer.Objects[0]).Fill);Equal(new Rgba(30,60,210),p2.ResolveStyle(p2.Layer.Objects[0]).Fill);
        using var scopedMerge=Open(OfdMerger.Build([new(plain)]));var m1=Body(scopedMerge,1);var m2=Body(scopedMerge,2);Equal(new Rgba(220,30,40),m1.ResolveStyle(m1.Layer.Objects[0]).Fill);Equal(new Rgba(30,60,210),m2.ResolveStyle(m2.Layer.Objects[0]).Fill);
        using var r=Source();var body=Body(r);var pen=body.Layer.DrawParameter!.Value;var resource=r.GetResources().Get(pen);var pack=new Ofdrw.Packaging.OfdPackageBuilder();
        foreach(var path in r.Parts){if(path==r.GetPagePath(1)){var x=r.ReadXmlPart(path);x.Root!.Add(OfdXml.Element("PageRes","../../PageStyle.xml"));pack.AddXml(path,x);}else pack.AddPart(path,r.ReadPart(path));}
        pack.AddXml("Doc_0/PageStyle.xml",OfdXml.Document(OfdXml.Element("Res",OfdXml.Element("DrawParams",resource.Descriptor.ToXml()))));using var shadow=Open(pack);ThrowsAny(()=>shadow.GetRenderableSequence(1));
        using var pageOnly=Open(Copy(shadow,(_,x)=>{if(x.Root!.Name==OfdXml.Namespace+"Res"&&x.Root.Descendants(OfdXml.Namespace+"CompositeGraphicUnit").Any())x.Descendants(OfdXml.Namespace+"DrawParam").Where(e=>e.Attribute("ID")?.Value==pen.ToString()).Remove();}));var inherited=Body(pageOnly);for(var n=0;n<body.Layer.Objects.Count;n++){var expected=body.ResolveStyle(body.Layer.Objects[n]);var actual=inherited.ResolveStyle(inherited.Layer.Objects[n]);Equal(true,expected.DashPattern.SequenceEqual(actual.DashPattern));Equal(expected with{DashPattern=actual.DashPattern},actual);}
    }
    private static void Edited()
    {
        using var r=Source(true);using var merged=Open(OfdMerger.Build([new(r),new(r)]));Equal(4,merged.GetPageCount());Equal("中文测试中文测试",string.Concat(merged.GetPageTextWithTemplates(1)));using var rotated=Open(new OfdEditor(r,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,2).Build());Equal(3,rotated.GetPageCount());_=PdfExporter.Build(rotated);_=PageRasterizer.Render(rotated,1,390,420);
    }
    private static void Fixtures()
    {
        using var r=Source(true);var pen=new OfdAnnotationEditor(r,Date);var id=pen.AddRectangle(1,new(new(110,95,20,15),new(150,30,170),"OFDRW.NET",Date,ReadOnly:false));pen.WrapInPageBlocks(1,id,2);using var annotated=Open(pen.Build());
        using var a=Open(new OfdAttachmentEditor(annotated).Add(new("style-data","中文.txt"),Encoding.UTF8.GetBytes("Style owned payload")).Add(new("style-empty","empty.bin"),[]).Build());using var nav=Open(new OfdNavigationEditor(a).Set(new([new("Style End",new(a.GetDocument().Pages[1].Id))],[new("样式目标",new(Bookmark:"Style End"))])).Build());
        var folder=ThirdTests.AssetDirectory;Directory.CreateDirectory(folder);Copy(nav).Write(Path.Combine(folder,"style-source.ofd"),overwrite:true);PdfExporter.Write(nav,Path.Combine(folder,"style-source.pdf"),flattenAnnotations:true,embedAttachments:true);
    }
    private static void Equal<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    private static Exception Error(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or KeyNotFoundException or ArgumentException or FormatException or OverflowException){return e;}throw new Exception("Expected explicit style refusal");}
    private static void ThrowsAny(Action action)=>_=Error(action);
}
