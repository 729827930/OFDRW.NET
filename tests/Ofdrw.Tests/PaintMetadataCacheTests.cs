using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class PaintMetadataCacheTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Immutable gradient metadata warm reads avoid repeated XML parsing allocations",Allocations),
        ("Cached gradient geometry stops channels and raw XML remain immutable snapshots",Snapshots),
        ("Cached invalid metadata retains failures without poisoning other paint readers",Failures),
        ("Concurrent gradient metadata publication is per-color and preserves one immutable result",Concurrent),
        ("Warm paint metadata does not bypass page color scopes Relative cycles or style budgets",Scopes),
        ("Shared gradient parameter Chinese documents retain native PDF SVG and edit merge bytes",Pipeline)
    ];
    static readonly XNamespace O=OfdXml.Namespace;
    static void Yes(bool value){if(!value)throw new Exception("Paint metadata cache mismatch");}
    static void Same(byte[] a,byte[] b)=>Yes(a.SequenceEqual(b));
    static Exception Refuse(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or KeyNotFoundException){return e;}throw new Exception("Expected paint refusal");}
    static OfdColor Paint(bool radial,int count=3,bool padded=false,OfdId? cs=null)
    {
        var stops=Enumerable.Range(0,count).Select(i=>new GradientStop(i/(count-1d),new([30+i*7,180-i*5,60+i*3],colorSpace:cs)));
        var color=radial?OfdColor.FromRadial(RadialShading.CreateWithStops(new(4,4),1,5,stops,3),201):OfdColor.FromAxial(AxialShading.CreateWithStops(new(0,0),new(8,0),stops,3),201);
        if(!padded)return color;var xml=color.ToXml("FillColor");foreach(var v in xml.Descendants(O+"Color"))v.SetAttributeValue("Value",new string(' ',200)+v.Attribute("Value")!.Value+new string(' ',200));return OfdColor.Parse(xml);
    }
    static object Read(OfdColor color,bool radial)=>radial?color.ReadRadial():color.ReadAxial();
    static IReadOnlyList<GradientStop> Stops(object value)=>value is RadialShading r?r.Stops:((AxialShading)value).Stops;
    static void Allocations()
    {
        var rows=new List<object>();var allocated=new List<long>();
        foreach(var radial in new[]{false,true})foreach(var count in new[]{2,3,16})
        {
            var color=Paint(radial,count,true);var start=GC.GetAllocatedBytesForCurrentThread();var first=Read(color,radial);var cold=GC.GetAllocatedBytesForCurrentThread()-start;var before=GC.GetAllocatedBytesForCurrentThread();long checksum=0;
            for(var n=0;n<512;n++){var model=Read(color,radial);checksum+=Stops(model).Count;}
            var warm=GC.GetAllocatedBytesForCurrentThread()-before;Yes(checksum==512*count);allocated.Add(warm);rows.Add(new{radial,stops=count,coldAllocatedBytes=cold,warmReads=512,warmAllocatedBytes=warm,warmLimitBytes=65536});
        }
        Directory.CreateDirectory(ThirdTests.AssetDirectory);File.WriteAllText(Path.Combine(ThirdTests.AssetDirectory,"paint-metadata-allocation.json"),JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true}));Yes(allocated.All(v=>v<65536));
    }
    static void Snapshots()
    {
        foreach(var radial in new[]{false,true})
        {
            var input=Paint(radial,padded:true).ToXml("FillColor");var before=OfdXml.Serialize(OfdXml.Document(new XElement(input)));var color=OfdColor.Parse(input);input.Descendants(O+"Color").First().SetAttributeValue("Value","255 255 255");var model=Read(color,radial);Yes(Stops(model)[0].Color.Values!.SequenceEqual(new[]{30,180,60}));
            Refuse(()=>((IList<GradientStop>)Stops(model))[0]=new(0,new([0,0,0])));Refuse(()=>((IList<int>)Stops(model)[0].Color.Values!)[0]=255);
            var xml=color.ToXml("FillColor");xml.Descendants(O+"Color").First().SetAttributeValue("Value","0 0 0");Same(before,OfdXml.Serialize(OfdXml.Document(color.ToXml("FillColor"))));Yes(Stops(Read(color,radial))[0].Color.Values!.SequenceEqual(new[]{30,180,60}));
            var changed=Stops(model)[0] with{Color=new([255,0,0])};Yes(changed.Color.Values![0]==255&&Stops(Read(color,radial))[0].Color.Values![0]==30);
        }
    }
    static void Failures()
    {
        foreach(var radial in new[]{false,true})
        {
            var x=Paint(radial).ToXml("FillColor");x.Elements().Single().SetAttributeValue("MapType","Repeat");var color=OfdColor.Parse(x);var original=OfdXml.Serialize(OfdXml.Document(color.ToXml("FillColor")));var first=Refuse(()=>Read(color,radial));for(var n=0;n<16;n++)Yes(ReferenceEquals(first,Refuse(()=>Read(color,radial))));Same(original,OfdXml.Serialize(OfdXml.Document(color.ToXml("FillColor"))));
            var valid=Paint(radial);_=Refuse(()=>Read(valid,!radial));var model=Read(valid,radial);Yes(Stops(model).Count==3);_=Refuse(()=>Read(valid,!radial));Yes(ReferenceEquals(model,Read(valid,radial)));
        }
        var basic=new OfdColor([1,2,3]);Refuse(()=>basic.ReadRadial());Refuse(()=>basic.ReadAxial());Yes(basic.IsBasic);
    }
    static void Concurrent()
    {
        foreach(var radial in new[]{false,true})
        {
            var color=Paint(radial,16,true);var results=new object[32];Parallel.For(0,results.Length,n=>results[n]=Read(color,radial));Yes(results.All(v=>ReferenceEquals(v,results[0])&&Stops(v).Count==16));var independent=Read(OfdColor.Parse(color.ToXml("FillColor")),radial);Yes(!ReferenceEquals(independent,results[0]));
        }
    }
    static OfdReader Open(OfdPackageBuilder p,ResourceLimits? limits=null){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false),resourceLimits:limits);}
    static OfdPackageBuilder Copy(OfdReader r,Action<string,XDocument> change)
    {var p=new OfdPackageBuilder();foreach(var name in r.Parts)if(name.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(name);change(name,x);p.AddXml(name,x);}else p.AddPart(name,r.ReadPart(name));return p;}
    static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    static OfdPackageBuilder ScopedSource()
    {var d=new FixedDocumentBuilder(new("paint-scope181"));var cs=d.AddColorSpace(new());var parent=d.AddDrawingParameter(new(FillColor:Paint(true,padded:true,cs:cs)));var child=d.AddDrawingParameter(new(Relative:parent));for(var n=0;n<2;n++)d.AddPage().AddPath(Rect(8,8),new(5,5,8,8),false,true,style:new(DrawParameter:child));return d.BuildPackage();}
    static void Scopes()
    {
        using var r=Open(ScopedSource());var pack=Copy(r,(name,x)=>{if(name==r.GetPagePath(2))x.Root!.AddFirst(OfdXml.Element("PageRes","../../Wrong.xml"));});pack.AddXml("Doc_0/Wrong.xml",OfdXml.Document(OfdXml.Element("Res",OfdXml.Element("ColorSpaces",new ColorSpaceDefinition(DeviceColorSpace.GRAY).ToXml(new(1))))));using var scoped=Open(pack);_=PageRasterizer.Render(scoped,1,40,40);Refuse(()=>PageRasterizer.Render(scoped,2,40,40));Refuse(()=>PdfExporter.Build(scoped));Refuse(()=>SvgPageExporter.Build(scoped,2));
        using var limited=Open(ScopedSource(),new(){Styles=new(MaxReferenceVisits:1)});Refuse(()=>PageRasterizer.Render(limited,1,40,40));var costs=limited.StyleUsage;Refuse(()=>PageRasterizer.Render(limited,1,40,40));Yes(costs==limited.StyleUsage);
        using var cycle=Open(Copy(r,(_,x)=>{foreach(var dp in x.Descendants(O+"DrawParam").Where(v=>v.Attribute("Relative")!=null))dp.SetAttributeValue("Relative",dp.Attribute("ID")!.Value);}));Refuse(()=>PageRasterizer.Render(cycle,1,40,40));var failures=cycle.StyleUsage;Refuse(()=>PageRasterizer.Render(cycle,1,40,40));Yes(failures==cycle.StyleUsage);
    }
    static OfdPackageBuilder Document(bool padded)
    {
        var d=new FixedDocumentBuilder(new("paint-metadata-cache181",Title:"复用绘制参数 Paint metadata",CreationDate:new(2026,11,4)),new(0,0,100,80));var cs=d.AddColorSpace(new());var axial=d.AddDrawingParameter(new(FillColor:Paint(false,padded:padded,cs:cs)));var radial=d.AddDrawingParameter(new(FillColor:Paint(true,padded:padded,cs:cs)));var relative=d.AddDrawingParameter(new(Relative:radial));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        var leaf=d.AddComposite(10,10,c=>c.AddPath(Rect(8,8),new(1,1,8,8),false,true,style:new(DrawParameter:relative)));var template=d.AddTemplate("复用参数",new(0,0,100,80));template.AddPath(Rect(90,8),new(5,5,90,8),false,true,style:new(DrawParameter:axial));
        for(var n=0;n<2;n++){var page=d.AddPage().UseTemplate(template.Id);for(var y=0;y<2;y++)for(var x=0;x<4;x++)page.AddPath(Rect(8,8),new(5+x*12,20+y*15,8,8),false,true,style:new(DrawParameter:(x+y)%2==0?axial:relative));page.AddComposite(leaf,new(65,25,20,20));page.AddText(n==0?"中文测试 Cache":"中文表单 Paint",new(5,62,90,15),font,4,x:1,y:8);}
        return d.BuildPackage();
    }
    static void Pipeline()
    {
        var source=Document(true);var control=Document(false);using var r=Open(source);using var c=Open(control);for(var n=1;n<=2;n++){Same(PageRasterizer.Render(r,n,200,160),PageRasterizer.Render(c,n,200,160));Same(SvgPageExporter.Build(r,n),SvgPageExporter.Build(c,n));}Same(PdfExporter.Build(r),PdfExporter.Build(c));
        using var e=Open(new OfdEditor(r,modificationDate:new(2026,11,4)).DuplicatePage(1,3).RotatePage(3,90).Build());using var m=Open(OfdMerger.Build([new(r),new(e)]));Yes(m.GetPageCount()==5);_=PdfExporter.Build(m);_=SvgPageExporter.Build(m,5);
        var folder=ThirdTests.AssetDirectory;Directory.CreateDirectory(folder);source.Write(Path.Combine(folder,"paint-metadata.ofd"),overwrite:true);control.Write(Path.Combine(folder,"paint-metadata-control.ofd"),overwrite:true);File.WriteAllBytes(Path.Combine(folder,"paint-metadata.pdf"),PdfExporter.Build(r));for(var n=1;n<=2;n++){File.WriteAllBytes(Path.Combine(folder,$"paint-metadata-{n}.svg"),SvgPageExporter.Build(r,n,new(PixelsPerMillimeter:2)));File.WriteAllBytes(Path.Combine(folder,$"paint-metadata-{n}.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(r,n,200,160)));}
    }
}
