using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Packaging;
using Ofdrw.Tool;

internal static class NinetyFifthTests
{
    internal static readonly (string Name,Action Run)[] Cases=[
        ("Text paint flags preserve XML projection defaults and explicit stroke-only models",Model),
        ("Original writer ABI stays intact and invisible paint flags remain explicit",Compatibility),
        ("Outlined text supports default black inherited pen horizontal scale and source Unicode",Paint),
        ("Text stroke paints before fill without scaling the millimetre pen",Order),
        ("Stroked CJK text survives template composite page rotation and merge",Editing),
        ("Text hairline and unsupported pen fail atomically without partial output",Invalid),
        ("Real stroked CJK OFD PDF SVG native samples are generated",Workflow)
    ];
    private static readonly byte[] Font=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    private static readonly XNamespace S="http://www.w3.org/2000/svg";
    private static OfdReader Open(OfdPackageBuilder package){var stream=new MemoryStream();package.Write(stream);stream.Position=0;return OfdReader.Open(stream);}
    private static OfdPackageBuilder Source(bool fill=false,double width=.4,double hscale=1,bool composition=false)
    {
        var d=new FixedDocumentBuilder(new("stroked-text95",Title:"中文轮廓 / outline text",CreationDate:new(2026,11,1)),new(2,3,60,40));var f=d.AddEmbeddedFont("Owned OFL CJK",Font);
        var pen=d.AddDrawingParameter(new(LineWidth:width,FillColor:new([220,30,40],alpha:180),StrokeColor:new([20,70,180],alpha:160)));
        var style=new GraphicStyle(DrawParameter:pen,Alpha:220,Transform:new(1,.12,.2,1,0,0),Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 40 0 L 40 12 L 0 12 C"),transformWithObject:true));
        var page=d.AddPage();page.AddPaintedText("中A",new(6,6,40,12),f,6,x:1,y:8,style:style,horizontalScale:hscale,stroke:true,fill:fill);
        if(composition)
        {
            var c=d.AddComposite(40,12,b=>b.AddPaintedText("中文",new(0,0,40,12),f,5,x:1,y:7,style:new(LineWidth:.3),stroke:true,fill:false));
            var t=d.AddTemplate("stroked template",new(2,3,60,40));t.AddComposite(c,new(6,23,40,12));page.UseTemplate(t.Id);
        }
        return d.BuildPackage();
    }
    private static XElement Svg(OfdReader r)=>XElement.Parse(Encoding.UTF8.GetString(SvgPageExporter.Build(r,1,new(PixelsPerMillimeter:2))));
    private static void Yes(bool b){if(!b)throw new Exception("Text paint assertion failed");}
    private static void Refuse(Action a){try{a();}catch(Exception e)when(e is NotSupportedException or InvalidDataException or ArgumentException){return;}throw new Exception("Expected explicit text paint refusal");}
    private static void Model()
    {
        using var r=Open(Source());var text=r.GetPage(1).TextObjects.Single();Yes(text.Stroke&&!text.Fill);var rebuilt=OfdPage.Create(new(99),[text]);Yes(rebuilt.TextObjects.Single().Stroke&&!rebuilt.TextObjects.Single().Fill);
        var plain=text with{Stroke=false,Fill=true};var xml=OfdPage.Create(new(98),[plain]).ToXml();Yes(!xml.Descendants(OfdXml.Namespace+"TextObject").Single().Attributes().Any(a=>a.Name=="Stroke"||a.Name=="Fill"));
    }
    private static void Compatibility()
    {
        foreach(var type in new[]{typeof(FixedPageBuilder),typeof(FixedBlockBuilder),typeof(FixedCompositeBuilder)})Yes(type.GetMethods().Single(m=>m.Name=="AddText").GetParameters().Length==9);
        Yes(typeof(FixedPageBuilder).GetMethods().Single(m=>m.Name=="AddOrientedText").GetParameters().Length==10);
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,20,10));var f=d.AddEmbeddedFont("Owned OFL",Font);d.AddPage().AddPaintedText("中",new(0,0,20,10),f,5,stroke:false,fill:false);using var r=Open(d.BuildPackage());Yes(PageRasterizer.Render(r,1,40,20).All(b=>b==255));Yes(PdfExporter.Build(r).Length>1000);var svg=Svg(r);Yes(svg.Descendants().Any(e=>(string?)e.Attribute("data-ofd-source-text")=="中"));Yes(!svg.Descendants(S+"use").Any());
    }
    private static void Paint()
    {
        foreach(var scale in new[]{.5,1d,2d})
        {
            using var r=Open(Source(hscale:scale));var svg=Svg(r);var paths=svg.Descendants(S+"path").Where(p=>p.Attribute("stroke-width")!=null).ToArray();Yes(paths.Length==2);Yes(!svg.Descendants(S+"mask").Any());Yes(paths.All(p=>(string?)p.Attribute("stroke-width")=="0.4"&&(string?)p.Attribute("fill")=="none"));Yes(string.Concat(svg.Descendants().Attributes("data-ofd-source-text").Select(a=>a.Value))=="中A");Yes(PdfExporter.Build(r).Length>1000);Yes(PageRasterizer.Render(r,1,120,80).Any(b=>b<220));
        }
        using var composed=Open(Source(composition:true));var g=composed.GetRenderableSequence(1).SelectMany(s=>s.Layer.Objects.Select(o=>(s,o))).First(e=>e.o.Style.DrawParameter==null);Yes(g.s.ResolvePaintStyle(g.o).Style.Stroke==new Rgba(0,0,0));
    }
    private static void Order()
    {
        using var r=Open(Source(fill:true));var svg=Svg(r);var group=svg.Descendants(S+"g").Single(e=>e.Attribute("data-ofd-source-text")!=null);var paths=group.Elements(S+"path").ToArray();Yes(paths.Length==4);for(var i=0;i<4;i+=2){Yes(paths[i].Attribute("stroke")!=null&&paths[i+1].Attribute("stroke")==null);Yes((string?)paths[i].Attribute("d")==(string?)paths[i+1].Attribute("d"));}
        var bytes=PdfExporter.Build(r);Yes(bytes.Length>1000);Yes(PageRasterizer.Render(r,1,120,80).Any(b=>b<220));
    }
    private static void Editing()
    {
        using var r=Open(Source(composition:true));using var edited=Open(new OfdEditor(r,modificationDate:new(2026,11,1)).DuplicatePage(1,2).RotatePage(2,90).Build());using var merged=Open(OfdMerger.Build([new(r),new(edited)]));Yes(merged.GetPageCount()==3);
        for(var i=1;i<=3;i++){var box=merged.GetPageBox(i);_=PageRasterizer.Render(merged,i,(int)box.Width*2,(int)box.Height*2);_=SvgPageExporter.Build(merged,i,new(PixelsPerMillimeter:2));}Yes(PdfExporter.Build(merged).Length>1000);
    }
    private static void Invalid()
    {
        using var bad=Open(Source(width:0));Refuse(()=>PageRasterizer.Render(bad,1,120,80));using var stream=new MemoryStream();stream.Write([7,8,9]);stream.Position=1;Refuse(()=>PdfExporter.Write(bad,stream));Yes(stream.Position==1&&stream.ToArray().SequenceEqual(new byte[]{7,8,9}));Refuse(()=>SvgPageExporter.Build(bad,1));
    }
    private static void Workflow()
    {
        var folder=ThirdTests.AssetDirectory;Directory.CreateDirectory(folder);var package=Source(fill:true,composition:true);package.Write(Path.Combine(folder,"text-paint95.ofd"),overwrite:true);using var r=Open(package);
        File.WriteAllBytes(Path.Combine(folder,"text-paint95.pdf"),PdfExporter.Build(r));File.WriteAllBytes(Path.Combine(folder,"text-paint95.svg"),SvgPageExporter.Build(r,1,new(PixelsPerMillimeter:2)));var rgb=PageRasterizer.Render(r,1,120,80);File.WriteAllBytes(Path.Combine(folder,"text-paint95.ppm"),Encoding.ASCII.GetBytes("P6\n120 80\n255\n").Concat(rgb).ToArray());
        using var e=Open(new OfdEditor(r,modificationDate:new(2026,11,1)).DuplicatePage(1,2).RotatePage(2,90).Build());var merge=OfdMerger.Build([new(r),new(e)]);merge.Write(Path.Combine(folder,"text-paint95-merged.ofd"),overwrite:true);using var m=Open(merge);File.WriteAllBytes(Path.Combine(folder,"text-paint95-merged.pdf"),PdfExporter.Build(m));
    }
}
