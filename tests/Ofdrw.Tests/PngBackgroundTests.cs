using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;
using Png=Ofdrw.Imaging.PngImage;

internal static class PngBackgroundTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Opaque PNG background retains physical and application fractional sample coverage",Physical),
        ("Opaque matte composes white ink multiple alpha layers and transparent PNG before quantization",Composite),
        ("PNG white defaults and explicit white retain original archive bytes and positional options",Legacy),
        ("Colored PNG ordered repeats quarter turns density and background metadata remain exact",Rotation),
        ("Transparent matte and late export failures reject without output or ownership changes",Refusals),
        ("Native colored background preserves tile phase and explicit source boundary mode",NativeScope)
    ];
    static readonly Rgba Background=new(17,31,47);
    static string Fixture(string n)=>Path.Combine(AppContext.BaseDirectory,"Fixtures","PngBackground",n);
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Refuse<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    static FixedDocumentBuilder Solid(bool application=false)
    {
        var d=new FixedDocumentBuilder(new("png-background139"),new(-3,7,10.2,4.1));var p=d.AddPage();
        if(application)p.SetArea(new(new(-3,7,10.2,4.1),ApplicationBox:new(-2.2,7.4,4.3,2.2)));
        p.AddPath(Rect(12,6),new(-3,7,12,6),false,true,fillColor:new(20,140,220));return d;
    }
    static void Physical()
    {
        foreach(var app in new[]{false,true})
        {
            using var r=Open(Solid(app).BuildPackage());var actual=PageRasterizer.RenderAtPixelsPerMillimeterOnBackground(r,1,2.5,Background);Eq(26*11*3,actual.Length);
            for(var y=0;y<11;y++)for(var x=0;x<26;x++)
            {
                var count=0;for(var sy=0;sy<8;sy++)for(var sx=0;sx<8;sx++)
                {var xx=-3m+(x+(sx+.5m)/8)/2.5m;var yy=7m+(y+(sy+.5m)/8)/2.5m;var inside=xx<7.2m&&yy<11.1m;if(app)inside=inside&&xx>=-2.2m&&xx<=2.1m&&yy>=7.4m&&yy<=9.6m;if(inside)count++;}
                var bg=new[]{17,31,47};var fg=new[]{20,140,220};for(var c=0;c<3;c++)Eq((byte)((fg[c]*count+bg[c]*(64-count)+32)/64),actual[(y*26+x)*3+c]);
            }
        }
    }
    static byte Mix(byte background,params(byte Color,int Alpha,int Denominator)[] layers)
    {
        long n=background,d=1;foreach(var layer in layers){n=checked(n*(layer.Denominator-layer.Alpha)+(long)layer.Color*layer.Alpha*d);d=checked(d*layer.Denominator);}return(byte)((2*n+d)/(2*d));
    }
    static void Composite()
    {
        var d=new FixedDocumentBuilder(new("png-matte-composite"),new(0,0,8,4));var image=d.AddRgbaImage(3,1,[201,100,50,0,201,100,50,128,0,0,255,255]);
        d.AddPage().AddPath(Rect(2,4),new(0,0,2,4),false,true,fillColor:new(255,255,255))
            .AddPath(Rect(2,4),new(2,0,2,4),false,true,fillColor:new(201,100,50),style:new(Alpha:128))
            .AddPath(Rect(2,4),new(2,0,2,4),false,true,fillColor:new(30,180,230),style:new(Alpha:64))
            .AddImage(image,new(4,0,3,4),new(Alpha:128));using var r=Open(d.BuildPackage());var pixels=PageRasterizer.RenderOnBackground(r,1,8,4,Background);
        var bg=new byte[]{17,31,47};var first=new byte[]{201,100,50};var second=new byte[]{30,180,230};
        for(var y=0;y<4;y++)for(var x=0;x<8;x++)for(var c=0;c<3;c++)
        {
            var expected=x switch{0 or 1=>(byte)255,2 or 3=>Mix(bg[c],(first[c],128,255),(second[c],64,255)),5=>Mix(bg[c],(first[c],16384,65025)),6=>Mix(bg[c],((byte)(c==2?255:0),128,255)),_=>bg[c]};Eq(expected,pixels[(y*8+x)*3+c]);
        }
        var exported=CanvasPngExporter.Build(r,new(PixelsPerMillimeter:1){Background=Background})[0];Eq(Background,exported.Background);var decoded=Png.Decode(exported.GetPngBytes());Eq(true,Enumerable.Range(0,32).All(i=>decoded.Rgba[4*i+3]==255));
    }
    static void Legacy()
    {
        using var r=OfdReader.Open(Fixture("physical.ofd"));var options=new CanvasPngOptions(PixelsPerMillimeter:2.5);var(doc,pages,ppm,rotation,index,pixels,bytes)=options;Eq(0,doc);Eq(2.5,ppm);Eq(0,rotation);Eq(ImageIndexBase.Page,index);Eq(4*1024*1024,pixels);Eq(32*1024*1024,bytes);Eq<IReadOnlyList<int>?>(null,pages);
        using var a=new MemoryStream();using var b=new MemoryStream();CanvasPngExporter.WriteArchive(r,a,options);CanvasPngExporter.WriteArchive(r,b,options with{Background=new(255,255,255)});
        Eq(true,a.ToArray().SequenceEqual(b.ToArray()));
#if NET10_0_OR_GREATER
        Eq(true,a.ToArray().SequenceEqual(File.ReadAllBytes(Fixture("physical.zip"))));
#else
        using(var za=new System.IO.Compression.ZipArchive(new MemoryStream(a.ToArray()),System.IO.Compression.ZipArchiveMode.Read))
        using(var zb=new System.IO.Compression.ZipArchive(File.OpenRead(Fixture("physical.zip")),System.IO.Compression.ZipArchiveMode.Read))
        {
            Eq(string.Join('|',zb.Entries.Select(e=>e.FullName)),string.Join('|',za.Entries.Select(e=>e.FullName)));
            foreach(var ea in za.Entries.Where(e=>e.FullName.EndsWith(".png",StringComparison.Ordinal)))
            {
                var eb=zb.GetEntry(ea.FullName)!;
                using var sa=new MemoryStream();using var sb=new MemoryStream();
                using(var s=ea.Open())s.CopyTo(sa);using(var s=eb.Open())s.CopyTo(sb);
                var da=Png.Decode(sa.ToArray());var db=Png.Decode(sb.ToArray());
                Eq(db.Width,da.Width);Eq(db.Height,da.Height);Eq(true,da.Rgba.AsSpan().SequenceEqual(db.Rgba));
            }
        }
#endif
        Eq(new Rgba(255,255,255),CanvasPngExporter.Build(r,options)[0].Background);
        var legacy=PageRasterizer.Render(r,1,26,11,default);Eq(true,legacy.SequenceEqual(PageRasterizer.RenderOnBackground(r,1,26,11,new(255,255,255))));
        using var composite=OfdReader.Open(Fixture("composite.ofd"));
        var compPng=PngEncoder.EncodeRgb(8,4,PageRasterizer.Render(composite,1,8,4));
        var compRef=File.ReadAllBytes(Fixture("composite-white-138.png"));
#if NET10_0_OR_GREATER
        Eq(true,compPng.SequenceEqual(compRef));
#else
        var decComp=Png.Decode(compPng);var decRef=Png.Decode(compRef);
        Eq(decRef.Width,decComp.Width);Eq(decRef.Height,decComp.Height);Eq(true,decComp.Rgba.AsSpan().SequenceEqual(decRef.Rgba));
#endif
        using var again=new MemoryStream();_=CanvasPngExporter.Build(r,options with{Background=Background});CanvasPngExporter.WriteArchive(r,again,options);Eq(true,again.ToArray().SequenceEqual(a.ToArray()));
    }
    static void Rotation()
    {
        var d=Solid();d.AddPage();using var r=Open(d.BuildPackage());var original=CanvasPngExporter.Build(r,new(PixelsPerMillimeter:2.5,PageIndexes:[1,0,1],IndexBase:ImageIndexBase.Sequence){Background=Background});
        foreach(var degree in new[]{0,90,180,270})
        {
            var pages=CanvasPngExporter.Build(r,new(PixelsPerMillimeter:2.5,Rotation:degree,PageIndexes:[1,0,1],IndexBase:ImageIndexBase.Sequence){Background=Background});Eq("1,0,1",string.Join(',',pages.Select(p=>p.Info.PageIndex)));
            for(var i=0;i<3;i++)
            {
                var a=Png.Decode(original[i].GetPngBytes());var b=Png.Decode(pages[i].GetPngBytes());Eq(Background,pages[i].Background);Eq((uint)2500,pages[i].Info.PixelsPerMeter);
                for(var y=0;y<a.Height;y++)for(var x=0;x<a.Width;x++){var(xx,yy)=degree switch{90=>(a.Height-1-y,x),180=>(a.Width-1-x,a.Height-1-y),270=>(y,a.Width-1-x),_=>(x,y)};for(var c=0;c<4;c++)Eq(a.Rgba[(y*a.Width+x)*4+c],b.Rgba[(yy*b.Width+xx)*4+c]);}
            }
        }
        using var output=new MemoryStream();CanvasPngExporter.WriteArchive(r,output,new(PixelsPerMillimeter:2.5){Background=Background});output.Position=0;using var zip=new ZipArchive(output,ZipArchiveMode.Read,true);using var stream=zip.GetEntry("manifest.json")!.Open();using var metadata=JsonDocument.Parse(stream);Eq("17,31,47",string.Join(',',metadata.RootElement.GetProperty("BackgroundRGB").EnumerateArray().Select(v=>v.GetInt32())));Eq(2,r.GetPageCount());
    }
    static void Refusals()
    {
        using var r=Open(Solid().BuildPackage());using var output=new MemoryStream();output.WriteByte(99);
        foreach(var bg in new Rgba?[]{null,default(Rgba),new(17,31,47,128)})
        {Refuse<NotSupportedException>(()=>CanvasPngExporter.WriteArchive(r,output,new(){Background=bg}));Eq(1L,output.Length);}
        Refuse<NotSupportedException>(()=>PageRasterizer.RenderOnBackground(r,1,8,8,new(1,2,3,0)));Refuse<NotSupportedException>(()=>PageRasterizer.RenderAtPixelsPerMillimeterOnBackground(r,1,1,new(1,2,3,128)));
        Refuse<ArgumentNullException>(()=>PageRasterizer.RenderOnBackground(null!,1,8,8,Background));Refuse<ArgumentNullException>(()=>PageRasterizer.RenderAtPixelsPerMillimeterOnBackground(null!,1,1,Background));
        Refuse<InvalidDataException>(()=>CanvasPngExporter.Build(r,new(MaxTotalPixels:1){Background=Background}));Refuse<InvalidDataException>(()=>CanvasPngExporter.Build(r,new(MaxOutputBytes:1){Background=Background}));
        var d=Solid();d.AddPage();using var good=Open(d.BuildPackage());var parts=new OfdPackageBuilder();foreach(var name in good.Parts){if(name==good.GetPagePath(2)){var xml=good.ReadXmlPart(name);xml.Root!.Add(new XElement(OfdXml.Namespace+"Unknown"));parts.AddXml(name,xml);}else parts.AddPart(name,good.ReadPart(name));}using var bad=Open(parts);Refuse<NotSupportedException>(()=>CanvasPngExporter.WriteArchive(bad,output,new(){Background=Background}));Eq(1L,output.Length);Eq(2,good.GetPageCount());
    }
    static void NativeScope()
    {
        var d=new FixedDocumentBuilder(new("background-boundary139"),new(0,0,80,60));d.AddPage().AddPath(PathData.Parse("M 10 10 L 30 30 L 50 10"),new(0,0,80,60),true,false,new(220,30,40),style:new(LineWidth:4){Cap="Butt",Join="Bevel"});using var r=Open(d.BuildPackage());
        var original=PageRasterizer.RenderOnBackground(r,1,640,480,Background,strokeBoundaries:StrokeBoundaryRule.SourceSpace);using var rotated=Open(new OfdEditor(r,modificationDate:new(2026,11,3)).RotatePage(1,90).Build());var actual=PageRasterizer.RenderOnBackground(rotated,1,480,640,Background,strokeBoundaries:StrokeBoundaryRule.SourceSpace);
        for(var y=0;y<480;y++)for(var x=0;x<640;x++)for(var c=0;c<3;c++)Eq(original[(y*640+x)*3+c],actual[(x*480+479-y)*3+c]);
        Eq(true,original.SequenceEqual(PageRasterizer.RenderAtPixelsPerMillimeterOnBackground(r,1,8,Background,strokeBoundaries:StrokeBoundaryRule.SourceSpace)));
    }
}
