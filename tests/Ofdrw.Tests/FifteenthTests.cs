using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class FifteenthTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("appearance RGB edits override palette and gray defaults without changing inherited shared parameters",Colors),
        ("appearance snapshots preserve explicit zero false and divergence across duplicated transformed pages",Snapshots),
        ("appearance fields reject incompatible kinds mixed templates and invalid widths atomically",Reject),
        ("appearance additional resources and expanded XML obey unchanged budgets before output",Limits),
        ("appearance visibility is recoverable and does not change underlying Unicode or image bytes",Visibility),
        ("appearance real CJK palette gray inherited pen fixture exports actual files",Fixtures)
    ];
    private static OfdReader Open(OfdPackageBuilder package){using var s=new MemoryStream();package.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static OfdReader Source()
    {
        var d=new FixedDocumentBuilder(new("owned-appearance",Title:"Original inherited colors",CreationDate:new(2020,1,2)),new(0,0,100,80));
        var font=d.AddEmbeddedFont("OFL layout CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var gray=d.AddColorSpace(new(DeviceColorSpace.GRAY,16));var palette=d.AddColorSpace(new(DeviceColorSpace.RGB,8,[[10,80,200],[180,20,70]]));var parent=d.AddDrawingParameters(lineWidth:1.5,cap:"Round",join:"Round");var child=d.AddDrawingParameters(relative:parent);var image=d.AddRgbImage(2,1,[255,0,0,0,255,0]);var template=d.AddTemplate("Header");template.AddText("OFDRW.NET",new(10,1,80,7),font,3,y:5,style:new(FillColor:new([12000],colorSpace:gray)));
        d.AddPage().UseTemplate(template.Id).AddText("中文测试",new(10,10,80,10),font,6,y:8,style:new(FillColor:new([14000],colorSpace:gray)))
            .AddPath(PathData.Parse("M 2 2 L 28 2 L 28 18 L 2 18 C"),new(10,30,30,20),stroke:true,fill:true,style:new(DrawParameter:child,FillColor:new(index:1,colorSpace:palette,alpha:201)))
            .AddPath(PathData.Parse("M 2 2 L 28 2 L 28 18 L 2 18 C"),new(55,30,30,20),stroke:false,fill:true)
            .AddImage(image,new(60,60,20,10));
        using var r=Open(d.BuildPackage());var result=new OfdPackageBuilder();
        foreach(var part in r.Parts)
        {
            if(!part.EndsWith(".xml")){result.AddPart(part,r.ReadPart(part));continue;}var xml=r.ReadXmlPart(part);
            if(part==r.GetDocumentPath())xml.Root!.RequireElement("CommonData").Add(OfdXml.Element("DefaultCS",gray));
            foreach(var e in xml.Descendants(OfdXml.Namespace+"DrawParam").Where(e=>(string?)e.Attribute("ID")==parent.ToString()))e.Add(new OfdColor([30000],alpha:181).ToXml("FillColor"),new OfdColor([5000]).ToXml("StrokeColor"));
            if(part==r.GetPagePath(1))xml.Root!.RequireElement("Content").RequireElement("Layer").SetAttributeValue("DrawParam",child);
            result.AddXml(part,xml);
        }
        return Open(result);
    }
    private static OfdEditor Edit(OfdReader r,EditLimits? limits=null)=>new(r,modificationDate:new(2026,10,28),limits:limits);
    private static GraphicObject Target(OfdReader r,int page=1)=>r.GetPage(page).Objects.First(o=>o.Kind=="PathObject");
    private static ResolvedGraphicStyle Style(OfdReader r,int page=1)=>r.GetDrawingSequence(page).Where(s=>!s.IsTemplate).SelectMany(s=>s.Layer.Objects.Select(o=>(s,o))).Where(v=>v.o.Kind=="PathObject").Select(v=>v.s.ResolveStyle(v.o)).First();
    private static void Colors()
    {
        using var input=Source();var old=Style(input);var e=Edit(input).SetObjectAppearance(1,Target(input).Id!.Value,new(FillColor:new(20,160,80,128),StrokeColor:new(20,40,200,191),LineWidth:2,Alpha:171));using var output=Open(e.Build());var actual=Style(output);Equal(new Rgba(20,160,80,128),actual.Fill);Equal(new Rgba(20,40,200,191),actual.Stroke);Equal((byte)171,actual.Alpha);Equal(2d,actual.LineWidth);Equal(old.Cap,actual.Cap);Equal(old.Join,actual.Join);
        var color=Target(output).ToXml().RequireElement("FillColor");Equal(false,color.Attribute("Index")!=null);var cs=output.GetResources().GetColorSpace(OfdId.Parse(color.RequireAttribute("ColorSpace")));Equal(DeviceColorSpace.RGB,cs.Type);Equal(8,cs.BitsPerComponent);Equal(input.GetResources().Resources.Count+1,output.GetResources().Resources.Count);
        Equal(2,output.GetResources().Resources.Count(r=>r.Descriptor.Kind==ResourceKind.DrawParam));Equal(true,output.GetResources().Resources.Where(r=>r.Descriptor.Kind==ResourceKind.DrawParam).Any(r=>r.Descriptor.ToXml().Attribute("Relative")!=null));Equal(old.Fill,Style(input).Fill);Equal(old.Stroke,Style(input).Stroke);Equal(old.LineWidth,Style(input).LineWidth);
        var p=PageRasterizer.Render(output,1,800,640);var alpha=(128*171+127)/255;var expected=new byte[]{20,160,80}.Select(c=>(byte)((c*alpha+255*(255-alpha)+127)/255)).ToArray();Exact(expected,p.AsSpan((320*800+200)*3,3).ToArray());
    }
    private static void Snapshots()
    {
        using var r=Source();var id=Target(r).Id!.Value;var editor=Edit(r).SetObjectAppearance(1,id,new(FillColor:new(10,20,30),Alpha:0,Visible:false)).DuplicatePage(1,2).SetObjectAppearance(2,id,new(Alpha:255,Visible:true)).TransformObject(2,id,new(1,.1,.2,1,0,0)).RotatePage(2,90);using var o=Open(editor.Build());Equal((byte)0,Style(o,1).Alpha);Equal(false,Style(o,1).Visible);Equal((byte)255,Style(o,2).Alpha);Equal(true,Style(o,2).Visible);Equal(new Rgba(10,20,30),Style(o,2).Fill);
        using var a=new MemoryStream();using var b=new MemoryStream();editor.Build().Write(a);editor.Build().Write(b);Exact(a.ToArray(),b.ToArray());
    }
    private static void Reject()
    {
        using var r=Source();var image=r.GetPage(1).Objects.Single(o=>o.Kind=="ImageObject").Id!.Value;var text=r.GetPage(1).Objects.Single(o=>o.Kind=="TextObject").Id!.Value;var id=Target(r).Id!.Value;var e=Edit(r);
        Throws<ArgumentException>(()=>e.SetObjectAppearance(1,id,new()));
        foreach(var p in new[]{new ObjectAppearance(LineWidth:0),new(LineWidth:double.NaN),new(LineWidth:1001)})Throws<NotSupportedException>(()=>e.SetObjectAppearance(1,id,p));
        Throws<NotSupportedException>(()=>e.SetObjectAppearance(1,image,new(FillColor:new(1,2,3))));Throws<NotSupportedException>(()=>e.SetObjectAppearance(1,text,new(StrokeColor:new(1,2,3))));Throws<ArgumentException>(()=>e.SetObjectAppearance(1,new(9999),new(Alpha:1)));var mixed=e.OverlayPage(1,r,1);Throws<NotSupportedException>(()=>mixed.SetObjectAppearance(1,id,new(Alpha:1)));
    }
    private static void Limits()
    {
        using var r=Source();var id=Target(r).Id!.Value;using var s=new MemoryStream();Throws<InvalidDataException>(()=>Edit(r,new(Merge:new(MaxResources:r.GetResources().Resources.Count))).SetObjectAppearance(1,id,new(FillColor:new(1,2,3))).Write(s));Equal(0L,s.Length);
        var e=Edit(r,new(MaxOperationWork:1));Throws<InvalidDataException>(()=>e.SetObjectAppearance(1,id,new(Visible:false)));using var unchanged=Open(e.Build());Equal(true,Style(unchanged).Visible);
    }
    private static void Visibility()
    {
        using var r=Source();var before=r.Parts.ToDictionary(p=>p,p=>r.ReadPart(p));var image=r.GetPage(1).Objects.Single(o=>o.Kind=="ImageObject").Id!.Value;using var o=Open(Edit(r).SetObjectAppearance(1,image,new(Visible:false)).Build());Equal("OFDRW.NET中文测试",string.Concat(o.GetPageText(1)));Equal(false,o.GetPage(1).Objects.Single(g=>g.Kind=="ImageObject").Style.Visible!.Value);foreach(var(p,data)in before)Exact(data,r.ReadPart(p));Equal(true,o.Parts.Any(p=>p.EndsWith(".png")));
    }
    private static void Fixtures()
    {
        using var r=Source();var source=new OfdPackageBuilder();foreach(var p in r.Parts)source.AddPart(p,r.ReadPart(p));source.Write(Path.Combine(ThirdTests.AssetDirectory,"appearance-source.ofd"),overwrite:true);var id=Target(r).Id!.Value;var e=Edit(r).SetObjectAppearance(1,id,new(FillColor:new(20,160,80,128),StrokeColor:new(20,40,200,191),LineWidth:2,Alpha:171));var package=e.Build();package.Write(Path.Combine(ThirdTests.AssetDirectory,"appearance-edited.ofd"),overwrite:true);using var o=Open(package);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"appearance-edited.pdf"),PdfExporter.Build(o));
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Exact(byte[] e,byte[] a){if(!e.SequenceEqual(a))throw new Exception("Byte/pixel mismatch.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
