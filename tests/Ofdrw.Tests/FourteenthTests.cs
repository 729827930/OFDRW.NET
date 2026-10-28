using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class FourteenthTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("world affine path editing preserves an exact sheared hard Boundary rather than its envelope",HardBoundary),
        ("text world affine editing preserves Unicode glyph mapping metrics and source inputs",Text),
        ("reflected image editing keeps pixel resources and actual native handedness",Reflection),
        ("object transforms compose with page turns moves duplicates and subsequent materialization",Sequence),
        ("object selection rejects templates missing IDs mixed source ambiguity and bad matrices atomically",Selection),
        ("object affine clips retain both TransFlag modes and source viewport intersections",Clips),
        ("object edit work and clip expansion limits reject before semantic output",Limits),
        ("foreign namespace text projection avoids expanded-name allocation fanout",ForeignProjection),
        ("real object editing fixture exports searchable CJK image and vector PDF",Fixtures)
    ];
    private static FixedDocumentBuilder Source()
    {
        var d=new FixedDocumentBuilder(new("owned-object-affine",Title:"Owned object edit",Author:"OFDRW.NET",CreationDate:new(2020,1,2)),new(10,20,100,80));var font=d.AddEmbeddedFont("Licensed layout CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf")));var image=d.AddRgbImage(2,1,[255,0,0,0,255,0]);var template=d.AddTemplate("Header",new(10,20,100,80));template.AddText("OFDRW.NET",new(14,24,85,8),font,3,y:6);
        d.AddPage().SetArea(new(new(10,20,100,80),new(14,24,92,72),new(15,25,90,70),new(11,21,98,78))).UseTemplate(template.Id)
          .AddText("中文测试",new(20,28,60,10),font,5,y:7)
          .AddPath(PathData.Parse("M -10 -10 L 45 -10 L 45 40 L -10 40 C"),new(20,40,25,20),stroke:false,fill:true,fillColor:new(10,80,200))
          .AddImage(image,new(65,70,20,10));return d;
    }
    private static OfdReader Open(OfdPackageBuilder builder){using var m=new MemoryStream();builder.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static OfdReader Input()=>Open(Source().BuildPackage());
    private static OfdEditor Edit(OfdReader source,EditLimits? limits=null)=>new(source,modificationDate:new(2026,10,28),limits:limits);
    private static GraphicObject Find(OfdReader r,string kind)=>r.GetPage(1).Objects.Single(o=>o.Kind==kind);
    private static OfdReader Mutate(OfdReader r,Action<XElement> action)
    {var b=new OfdPackageBuilder();foreach(var part in r.Parts){if(part==r.GetPagePath(1)){var x=r.ReadXmlPart(part);action(x.Root!);b.AddXml(part,x);}else b.AddPart(part,r.ReadPart(part));}return Open(b);}
    private static void HardBoundary()
    {
        using var source=Input();var path=Find(source,"PathObject");using var result=Open(Edit(source).TransformObject(1,path.Id!.Value,new(1,.2,.35,1,3,-1)).Build());var output=Find(result,"PathObject");Equal(true,output.Style.Clips!=null);var pixels=PageRasterizer.Render(result,1,800,640);var checkedPixels=0;
        for(var y=180;y<410;y+=3)for(var x=140;x<540;x+=3)
        {
            var wx=10+(x+.5)/8;var wy=20+(y+.5)/8;var ox=(wx-3-.35*(wy+1))/.93;var oy=(wy+1-.2*(wx-3))/.93;
            if(new[]{Math.Abs(ox-20),Math.Abs(ox-45),Math.Abs(oy-40),Math.Abs(oy-60)}.Min()<.5)continue;
            if(wy>=70||wy<=39)continue;var expected=ox>20&&ox<45&&oy>40&&oy<60?new byte[]{10,80,200}:new byte[]{255,255,255};Exact(expected,pixels.AsSpan((y*800+x)*3,3).ToArray());checkedPixels++;
        }
        Equal(true,checkedPixels>1000);Equal(source.GetPageArea(1),result.GetPageArea(1));
    }
    private static void Text()
    {
        using var source=Input();var input=Find(source,"TextObject");var bytes=source.Parts.ToDictionary(p=>p,p=>source.ReadPart(p));var matrix=new AffineMatrix(1.2,0,.1,.9,5,-2);using var result=Open(Edit(source).TransformObject(1,input.Id!.Value,matrix).Build());var text=result.GetPage(1).TextObjects.Single(t=>string.Concat(t.Codes.Select(c=>c.Text))=="中文测试");var code=text.Codes.Single();Equal("中文测试",code.Text);Equal(5d,text.Size);Equal("5 5 5",code.DeltaX!);var xml=result.GetPage(1).Objects.Single(o=>o.Kind=="TextObject"&&string.Concat(o.ToXml().Elements(OfdXml.Namespace+"TextCode").Select(e=>e.Value))=="中文测试");var point=xml.TransformPoint(new(code.X!.Value,code.Y!.Value));Near(32.5,point.X);Near(29.5,point.Y);
        foreach(var(path,data)in bytes)Exact(data,source.ReadPart(path));Equal("OFDRW.NET中文测试",string.Concat(result.GetPageText(1)));Equal(true,PdfExporter.Build(result).Length>1000);
    }
    private static void Reflection()
    {
        using var source=Input();using var result=Open(Edit(source).TransformObject(1,Find(source,"ImageObject").Id!.Value,new(-1,0,0,1,150,0)).Build());var pixels=PageRasterizer.Render(result,1,800,640);Exact([0,255,0],pixels.AsSpan((440*800+480)*3,3).ToArray());Exact([255,0,0],pixels.AsSpan((440*800+560)*3,3).ToArray());Equal(true,PdfExporter.Build(result).Length>1000);
    }
    private static void Sequence()
    {
        using var source=Input();var id=Find(source,"TextObject").Id!.Value;using var result=Open(Edit(source).TransformObject(1,id,new(1,0,0,1,3,4)).RotatePage(1,90).DuplicatePage(1,2).MovePage(2,1).Build());Equal(2,result.GetPageCount());Equal(new Box(10,20,80,100),result.GetPageBox(1));Equal("OFDRW.NET中文测试",string.Concat(result.GetPageText(2)));
        var edit=Edit(source).RotatePage(1,90).TransformObject(1,id,new(1,0,0,1,2,3));using var after=Open(edit.Build());var text=after.GetPage(1).TextObjects.Single(t=>string.Concat(t.Codes.Select(c=>c.Text))=="中文测试");var box=text.Boundary;var c=text.Codes.Single();var point=after.GetPage(1).Objects.Single(o=>o.Id==text.Id).TransformPoint(new(c.X!.Value,c.Y!.Value));Near(77,point.X);Near(33,point.Y);
        using var materialized=Open(Edit(source).OverlayPage(1,source,1,dx:1).Build());var target=materialized.GetPage(1).Objects.First(o=>o.Kind=="ImageObject").Id!.Value;using var again=Open(Edit(materialized).TransformObject(1,target,new(1,0,0,1,-3,0)).Build());Equal(1,again.GetPageCount());
    }
    private static void Selection()
    {
        using var source=Input();var id=Find(source,"PathObject").Id!.Value;var e=Edit(source);Throws<ArgumentException>(()=>e.TransformObject(1,new(9999),AffineMatrix.Identity));var template=source.GetDocument().Templates.Single();var templateObject=source.GetTemplate(template.Id).Objects.Single().Id!.Value;Throws<ArgumentException>(()=>e.TransformObject(1,templateObject,AffineMatrix.Identity));
        foreach(var matrix in new[]{new AffineMatrix(0,0,0,0,0,0),new(1,0,0,1,1000001,0),new(1001,0,0,1,0,0)})Throws<NotSupportedException>(()=>e.TransformObject(1,id,matrix));using var plain=Open(e.Build());Equal("中文测试",string.Concat(plain.GetPageText(1)));
        var mixed=Edit(source).OverlayPage(1,source,1);Throws<NotSupportedException>(()=>mixed.TransformObject(1,id,AffineMatrix.Identity));Equal(1,mixed.PageCount);
    }
    private static void Clips()
    {
        using var original=Input();foreach(var flag in new[]{false,true})
        {
            using var source=Mutate(original,root=>{var path=root.Descendants(OfdXml.Namespace+"PathObject").Single();path.SetAttributeValue("CTM","1 0.1 0.2 1 0 0");path.Add(ClipSet.Polygon(PathData.Parse("M 0 0 L 14 0 L 14 15 L 0 15 C"),new(1,0,0,1,2,0),flag).ToXml());});
            var id=Find(source,"PathObject").Id!.Value;using var result=Open(Edit(source).TransformObject(1,id,new(1,0,0,1,4,3)).Build());var full=PageRasterizer.Render(source,1,800,640);var moved=PageRasterizer.Render(result,1,800,640);
            for(var y=180;y<350;y++)for(var x=75;x<320;x++)for(var c=0;c<3;c++)Equal(full[(y*800+x)*3+c],moved[((y+24)*800+x+32)*3+c]);
        }
    }
    private static void Limits()
    {
        using var source=Input();var id=Find(source,"PathObject").Id!.Value;var limited=Edit(source,new(MaxOperationWork:1));Throws<InvalidDataException>(()=>limited.TransformObject(1,id,AffineMatrix.Identity));using var unchanged=Open(limited.Build());Equal("中文测试",string.Concat(unchanged.GetPageText(1)));
        using var stream=new MemoryStream();Throws<InvalidDataException>(()=>Edit(source,new(MaxExpandedObjects:1)).TransformObject(1,id,new(1,.2,0,1,0,0)).Write(stream));Equal(0L,stream.Length);
    }
    private static void Fixtures()
    {
        var builder=Source();builder.Write(Path.Combine(ThirdTests.AssetDirectory,"object-edit-source.ofd"),overwrite:true);using var source=Input();var editor=Edit(source).TransformObject(1,Find(source,"PathObject").Id!.Value,new(1,.2,.35,1,3,-1)).TransformObject(1,Find(source,"ImageObject").Id!.Value,new(-1,0,0,1,150,0)).TransformObject(1,Find(source,"TextObject").Id!.Value,new(1.2,0,.1,.9,5,-2));var package=editor.Build();package.Write(Path.Combine(ThirdTests.AssetDirectory,"object-edit-sample.ofd"),overwrite:true);using var r=Open(package);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"object-edit-sample.pdf"),PdfExporter.Build(r));Equal(1,r.GetPageCount());
    }
    private static void ForeignProjection()
    {
        var foreign=XNamespace.Get("urn:owned:"+new string('x',32768));var layer=OfdXml.Element("Layer",new XAttribute("ID",1));for(var i=0;i<64;i++)layer.Add(new XElement(foreign+"TextObject",new XAttribute("ID",i+2)));
        var xml=OfdXml.Document(OfdXml.Element("Page",OfdXml.Element("Content",layer)));var before=GC.GetAllocatedBytesForCurrentThread();var page=OfdPage.Parse(xml);var allocated=GC.GetAllocatedBytesForCurrentThread()-before;Equal(64,page.Objects.Count);Equal(0,page.TextObjects.Count);Equal(true,allocated<1024*1024);
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Near(double e,double a){if(Math.Abs(e-a)>1e-10)throw new Exception($"Expected {e}, actual {a}.");}
    private static void Exact(byte[] e,byte[] a){if(!e.SequenceEqual(a))throw new Exception("Pixel/byte mismatch.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
