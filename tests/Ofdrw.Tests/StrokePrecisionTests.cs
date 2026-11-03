using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Graphics;
using Ofdrw.Tool;

internal static class StrokePrecisionTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Stroke exact affine scan matches independent Fraction at882 frozen cap pixels in both orientations",Fraction),
        ("Stroke exact lattice retains density negative origin and tile seam correspondence",Frames),
        ("Stroke nonzero union does not multiply opacity at overlapping pen primitives",Opacity),
        ("Stroke equal shared crossings retain continuous partial-alpha solid coverage",Shared),
        ("Stroke exact arithmetic and shared retained memory obey existing page limits",Budget),
        ("Stroke-specific fix leaves original134 full8ppm text raster and references unchanged",TextScope)
    ];
    static string Fixture(string n)=>Path.Combine(AppContext.BaseDirectory,"Fixtures","StrokePrecision",n);
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static OfdReader Open(Ofdrw.Packaging.OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static OfdReader Line(double pageX=0,double pageY=0)
    {
        var d=new FixedDocumentBuilder(new("exact-stroke137"),new(pageX,pageY,150,120));
        d.AddPage().AddPath(PathData.Parse("M 55 15 L 65 5"),new(pageX+10,pageY+15,120,90),true,false,new(220,30,40),style:new(LineWidth:4){Cap="Butt",Join="Miter",DashPattern=Array.Empty<double>(),DashOffset=0,MiterLimit=3.528});return Open(d.BuildPackage());
    }
    static void Fraction()
    {
        using var r=Line();var image=PageRasterizer.Render(r,1,900,720);using var e=Open(new OfdEditor(r,modificationDate:new(2026,11,3)).RotatePage(1,90).Build());var rotated=PageRasterizer.Render(e,1,720,900);
        using var gold=JsonDocument.Parse(File.ReadAllBytes(Fixture("fraction-caps.json")));var rows=gold.RootElement.GetProperty("rows").EnumerateArray().ToArray();Eq(882,rows.Length);
        foreach(var row in rows)
        {
            var x=row.GetProperty("x").GetInt32();var y=row.GetProperty("y").GetInt32();var rgb=row.GetProperty("RGB").EnumerateArray().Select(v=>v.GetByte()).ToArray();
            for(var c=0;c<3;c++){Eq(rgb[c],image[(y*900+x)*3+c]);Eq(rgb[c],rotated[(x*720+719-y)*3+c]);}
        }
        for(var y=0;y<720;y++)for(var x=0;x<900;x++)for(var c=0;c<3;c++)Eq(image[(y*900+x)*3+c],rotated[(x*720+719-y)*3+c]);
    }
    static void Frames()
    {
        using var a=Line();using var b=Line(-20,-30);var first=PageRasterizer.Render(a,1,900,720);Eq(true,first.SequenceEqual(PageRasterizer.Render(b,1,900,720)));Eq(true,first.SequenceEqual(PageRasterizer.RenderAtPixelsPerMillimeter(a,1,6)));
        using var repeated=Open(new OfdEditor(a,modificationDate:new(2026,11,3)).DuplicatePage(1,2).Build());Eq(true,first.SequenceEqual(PageRasterizer.Render(repeated,2,900,720)));
    }
    static void Opacity()
    {
        var d=new FixedDocumentBuilder(new("stroke-union"),new(0,0,80,60));d.AddPage().AddPath(PathData.Parse("M 20 20 L 40 20 L 40 40"),new(0,0,80,60),true,false,new(255,0,0),style:new(LineWidth:4,Alpha:128){Join="Miter",MiterLimit=4});using var r=Open(d.BuildPackage());var px=PageRasterizer.Render(r,1,320,240);var at=(80*320+160)*3;Eq((byte)255,px[at]);Eq((byte)127,px[at+1]);Eq((byte)127,px[at+2]);
    }
    static void Shared()
    {
        OfdReader Draw(string data){var d=new FixedDocumentBuilder(new("stroke-shared"),new(0,0,80,60));d.AddPage().AddPath(PathData.Parse(data),new(0,0,80,60),true,false,new(255,0,0),style:new(LineWidth:4,Alpha:128));return Open(d.BuildPackage());}
        using var split=Draw("M 10 10 L 30.0625 10 L 50 10");using var whole=Draw("M 10 10 L 50 10");Eq(true,PageRasterizer.Render(split,1,80,60).SequenceEqual(PageRasterizer.Render(whole,1,80,60)));
    }
    static void Budget()
    {
        void Refuse(OfdReader r,string part)
        {try{_=PageRasterizer.Render(r,1,1,1);}catch(InvalidDataException e)when(e.Message.Contains(part,StringComparison.Ordinal)){return;}throw new Exception("Expected original bounded refusal: "+part);}
        var expensive=new FixedDocumentBuilder(new("stroke-work-bound"),new(0,0,4,4));var workCommands=new List<PathCommand>{new("M",1,1)};
        for(var i=1;i<2000;i++)workCommands.Add(new("L",1+i%2,1+(i%100)*.001));expensive.AddPage().AddPath(new(workCommands),new(0,0,4,4),true,false,style:new(Transform:new(1,0,0,1,double.Epsilon,0),LineWidth:.1){Join="Bevel"});using var work=Open(expensive.BuildPackage());Refuse(work,"work limit");
        var retained=new FixedDocumentBuilder(new("stroke-memory-bound"),new(0,0,4,4));var commands=new List<PathCommand>{new("M",1,1)};for(var i=1;i<10000;i++)commands.Add(new("L",1+i%2,1+(i%100)*.001));retained.AddPage().AddPath(new(commands),new(0,0,4,4),true,false,style:new(LineWidth:.1){Join="Bevel"});using var memory=Open(retained.BuildPackage());Refuse(memory,"shared4MiB");
    }
    static void TextScope()
    {
        using var r=OfdReader.Open(Fixture("text8-original.ofd"));for(var page=1;page<=2;page++)
        {
            var reference=Ofdrw.Imaging.PngImage.Decode(File.ReadAllBytes(Fixture("text8-native-"+page+".png")));var actual=PageRasterizer.Render(r,page,960,720);Eq(960,reference.Width);Eq(720,reference.Height);
            for(var i=0;i<actual.Length/3;i++)for(var c=0;c<3;c++)Eq(reference.Rgba[i*4+c],actual[i*3+c]);
        }
    }
}
