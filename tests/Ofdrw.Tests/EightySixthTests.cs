using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using PngImage=Ofdrw.Imaging.PngImage;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class EightySixthTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Physical PNG scale uses ceil without stretching and clips fractional page samples",Physical),
        ("Physical PNG exact rational pattern shares density and physical clipping",Pattern),
        ("PNG exporter quarter turns are exact pixel permutations with density metadata",Rotation),
        ("PNG selection retains order and duplicates with explicit filename collision refusal",Selection),
        ("PNG export preflights occurrence dimensions aggregate pixels and encoded bytes",Budgets),
        ("PNG archive is deterministic staged no overwrite and leaves reader stream owned",Archive),
        ("PNG export late unsupported signed restricted and disposed sources refuse",Refusals),
        ("PNG physical metadata preserves original encoder bytes and opaque RGB pixels",Metadata)
    ];
    private static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    private static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static FixedDocumentBuilder Solid(bool pattern=false)
    {
        var b=new FixedDocumentBuilder(new("PNG86"),new(-3,7,10.2,4.1));var paint=pattern?OfdColor.FromPattern(new(new(1),20,20,Rect(20,20),new([20,140,220]),20,20)):new OfdColor([20,140,220]);
        b.AddPage().AddPath(Rect(12,6),new(-3,7,12,6),stroke:false,fill:true,style:new(FillColor:paint));return b;
    }
    private static void Equal<T>(T e,T a){if(!Equals(e,a))throw new Exception($"Expected {e}, actual {a}");}
    private static void Refuse(Action f){try{f();}catch(Exception e)when(e is ArgumentException or IOException or InvalidDataException or NotSupportedException or InvalidOperationException){return;}throw new Exception("Expected bounded refusal");}
    private static void Physical()
    {
        using var r=Open(Solid().BuildPackage());var rgb=PageRasterizer.RenderAtPixelsPerMillimeter(r,1,2.5);Equal((26,11),PageRasterizer.SizeAtPixelsPerMillimeter(r.GetPageBox(1),2.5));
        // Width25.5 andheight10.25 pixels:50% finalcolumn,25% finalrow,12.5% corner.
        foreach(var (x,y,coverage)in new[]{(0,0,1d),(24,9,1d),(25,9,.5),(24,10,.25),(25,10,.125)})for(var c=0;c<3;c++)Equal((byte)Math.Floor(new[]{20d,140d,220d}[c]*coverage+255*(1-coverage)+.5),rgb[(y*26+x)*3+c]);
        var legacy=PageRasterizer.Render(r,1,26,11);Equal((byte)20,legacy[(10*26+25)*3]);
    }
    private static void Pattern()
    {
        using var a=Open(Solid().BuildPackage());using var b=Open(Solid(true).BuildPackage());Equal(true,PageRasterizer.RenderAtPixelsPerMillimeter(a,1,2.5).SequenceEqual(PageRasterizer.RenderAtPixelsPerMillimeter(b,1,2.5)));
        var d=new FixedDocumentBuilder(defaultPageBox:new(-3,7,10.2,4.1));var paint=OfdColor.FromPattern(new(new(1),2,1.2,Rect(2,1.2),new([20,140,220]),3.5,2.2));d.AddPage().AddPath(Rect(12,6),new(-3,7,12,6),stroke:false,fill:true,style:new(FillColor:paint));using var r=Open(d.BuildPackage());var rgb=PageRasterizer.RenderAtPixelsPerMillimeter(r,1,2.5);
        for(var y=0;y<11;y++)for(var x=0;x<26;x++)
        {var n=0;for(var sy=0;sy<8;sy++)for(var sx=0;sx<8;sx++){var px=(x+(sx+.5m)/8)/2.5m;var py=(y+(sy+.5m)/8)/2.5m;if(px<10.2m&&py<4.1m&&px%3.5m<2&&py%2.2m<1.2m)n++;}for(var c=0;c<3;c++)Equal((byte)Math.Round((new[]{20m,140m,220m}[c]*n+255*(64-n))/64,MidpointRounding.AwayFromZero),rgb[(y*26+x)*3+c]);}
    }
    private static void Rotation()
    {
        using var r=Open(Solid().BuildPackage());var basePixels=PngImage.Decode(CanvasPngExporter.Build(r,new(PixelsPerMillimeter:2.5))[0].GetPngBytes());
        foreach(var degree in new[]{0,90,180,270})
        {
            var page=CanvasPngExporter.Build(r,new(PixelsPerMillimeter:2.5,Rotation:degree))[0];var decoded=PngImage.Decode(page.GetPngBytes());Equal(degree is 90 or 270?11:26,decoded.Width);Equal(degree is 90 or 270?26:11,decoded.Height);
            for(var y=0;y<11;y++)for(var x=0;x<26;x++){var(dx,dy)=degree switch{90=>(10-y,x),180=>(25-x,10-y),270=>(y,25-x),_=>(x,y)};for(var c=0;c<4;c++)Equal(basePixels.Rgba[(y*26+x)*4+c],decoded.Rgba[(dy*decoded.Width+dx)*4+c]);}
            Equal((uint)2500,page.Info.PixelsPerMeter);var copy=page.GetPngBytes();copy[0]=0;Equal((byte)137,page.GetPngBytes()[0]);
        }
    }
    private static void Selection()
    {var b=Solid();b.AddPage();using var r=Open(b.BuildPackage());var v=CanvasPngExporter.Build(r,new(PageIndexes:[1,0,1],PixelsPerMillimeter:1,IndexBase:ImageIndexBase.Sequence));Equal("1,0,1",string.Join(',',v.Select(p=>p.Info.PageIndex)));Equal("page-0.png,page-1.png,page-2.png",string.Join(',',v.Select(p=>p.Info.EntryName)));Refuse(()=>CanvasPngExporter.Build(r,new(PageIndexes:[0,0])));Refuse(()=>CanvasPngExporter.Build(r,new(PageIndexes:[0,2])));Equal(2,CanvasPngExporter.Build(r,new(PageIndexes:[])).Count);}
    private static void Budgets()
    {using var r=Open(Solid().BuildPackage());foreach(var o in new[]{new CanvasPngOptions(PixelsPerMillimeter:double.NaN),new(PixelsPerMillimeter:0),new(PixelsPerMillimeter:1001),new(Rotation:45),new(IndexBase:(ImageIndexBase)999),new(MaxTotalPixels:1),new(MaxOutputBytes:1),new(PageIndexes:Enumerable.Repeat(0,33).ToArray(),IndexBase:ImageIndexBase.Sequence),new(PixelsPerMillimeter:1000)})Refuse(()=>CanvasPngExporter.Build(r,o));var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,500,500));d.AddPage();using var large=Open(d.BuildPackage());Refuse(()=>CanvasPngExporter.Build(large,new(PageIndexes:[0,0,0,0,0],IndexBase:ImageIndexBase.Sequence)));Refuse(()=>PageRasterizer.SizeAtPixelsPerMillimeter(new(0,0,1e300,1),2));}
    private static void Archive()
    {
        using var r=Open(Solid().BuildPackage());using var a=new MemoryStream();using var b=new MemoryStream();CanvasPngExporter.WriteArchive(r,a);CanvasPngExporter.WriteArchive(r,b);Equal(true,a.ToArray().SequenceEqual(b.ToArray()));a.Position=0;using(var z=new ZipArchive(a,ZipArchiveMode.Read,true)){Equal("manifest.json,page-0.png",string.Join(',',z.Entries.Select(e=>e.FullName)));using var stream=z.GetEntry("manifest.json")!.Open();using var json=JsonDocument.Parse(stream);Equal(0,json.RootElement.GetProperty("Pages")[0].GetProperty("PageIndex").GetInt32());}a.WriteByte(1);Equal(1,r.GetPageCount());
        var folder=Path.Combine(Path.GetTempPath(),"ofdrw-png86-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);try{var path=Path.Combine(folder,"result.zip");CanvasPngExporter.WriteArchive(r,path);var bytes=File.ReadAllBytes(path);Refuse(()=>CanvasPngExporter.WriteArchive(r,path));Equal(true,bytes.SequenceEqual(File.ReadAllBytes(path)));Equal(1,Directory.GetFiles(folder).Length);}finally{Directory.Delete(folder,true);}
    }
    private static void Refusals()
    {
        var b=Solid();b.AddPage();using var good=Open(b.BuildPackage());var parts=new OfdPackageBuilder();foreach(var name in good.Parts){if(name==good.GetPagePath(2)){var x=good.ReadXmlPart(name);x.Root!.Add(new System.Xml.Linq.XElement(OfdXml.Namespace+"Unsupported"));parts.AddXml(name,x);}else parts.AddPart(name,good.ReadPart(name));}using var bad=Open(parts);using var target=new MemoryStream();Refuse(()=>CanvasPngExporter.WriteArchive(bad,target));Equal(0L,target.Length);
        var restricted=new FixedDocumentBuilder(defaultPageBox:new(0,0,5,5)){Permissions=new(edit:false)};restricted.AddPage();using var rr=Open(restricted.BuildPackage());Refuse(()=>CanvasPngExporter.Build(rr));var tagged=new OfdPackageBuilder();foreach(var name in good.Parts){if(name==good.Root.Documents[0].DocumentRoot){var x=good.ReadXmlPart(name);x.Root!.Add(new System.Xml.Linq.XElement(OfdXml.Namespace+"CustomTags","missing-never-read.xml"));tagged.AddXml(name,x);}else tagged.AddPart(name,good.ReadPart(name));}using var tr=Open(tagged);Refuse(()=>CanvasPngExporter.Build(tr));good.Dispose();Refuse(()=>CanvasPngExporter.Build(good));
    }
    private static void Metadata()
    {
        var old=PngEncoder.EncodeRgb(1,1,[20,140,220]);var png=PngEncoder.EncodeRgb(1,1,[20,140,220],2500);Equal(old.Length+21,png.Length);Equal(true,old.AsSpan(0,33).SequenceEqual(png.AsSpan(0,33)));Equal((uint)2500,BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(41,4)));Equal((byte)1,png[49]);Equal(true,old.AsSpan(33).SequenceEqual(png.AsSpan(54)));Equal((byte)255,PngImage.Decode(png).Rgba[3]);Refuse(()=>PngEncoder.EncodeRgb(1,1,[1,2,3],0));
    }
}
