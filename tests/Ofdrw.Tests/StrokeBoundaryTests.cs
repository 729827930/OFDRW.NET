using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class StrokeBoundaryTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Source-owned stroke boundaries retain the original full canvas under all quarter turns",QuarterTurns),
        ("Stroke boundary ownership matches independent inverse rectangles with reflection shear and exact neighbors",Inverse),
        ("Stroke shared equal intersections reverse and duplicate without holes or repeated alpha",Union),
        ("Singular stroke transforms retain zero area coverage without boundary fallback",Collapsed)
    ];
    static string Fixture(string n)=>Path.Combine(AppContext.BaseDirectory,"Fixtures","StrokePrecision",n);
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static byte[] RGB(string file)
    {var p=Ofdrw.Imaging.PngImage.Decode(File.ReadAllBytes(file));return Enumerable.Range(0,p.Width*p.Height).SelectMany(i=>new[]{p.Rgba[4*i],p.Rgba[4*i+1],p.Rgba[4*i+2]}).ToArray();}
    static void QuarterTurns()
    {
        using var source=OfdReader.Open(Fixture("pen-original.ofd"));var original=PageRasterizer.Render(source,1,900,720);
        Eq(true,original.SequenceEqual(RGB(Fixture("pen-native-137.png"))));
        foreach(var degree in new[]{90,180,270})
        {
            using var rotated=Open(new OfdEditor(source,modificationDate:new(2026,11,3)).RotatePage(1,degree).Build());
            var width=degree==180?900:720;var height=degree==180?720:900;var actual=PageRasterizer.Render(rotated,1,width,height,0,StrokeBoundaryRule.SourceSpace);
            if(degree==90)Eq(true,PageRasterizer.Render(rotated,1,width,height).SequenceEqual(RGB(Fixture("pen-rotated-137.png"))));
            for(var y=0;y<720;y++)for(var x=0;x<900;x++)
            {
                var (xx,yy)=degree switch{90=>(719-y,x),180=>(899-x,719-y),_=>(y,899-x)};
                for(var c=0;c<3;c++)Eq(original[(y*900+x)*3+c],actual[(yy*width+xx)*3+c]);
            }
        }
    }
    static readonly AffineMatrix[] Matrices=[
        AffineMatrix.Identity,new(0,1,-1,0,8,0),new(-1,0,0,-1,8,8),new(0,-1,1,0,0,8),
        new(-1,0,0,1,8,0),new(1,0,0,-1,0,8),new(1,0,.5,1,-1,0),new(1,.5,0,1,0,-1),
        // Exact boundary samples beyond each page edge must be clamped after
        // ownership is decided, never shifted into the first/last pixel.
        new(-1,0,0,1,1,0),new(1,0,0,-1,0,2.5),new(-1,0,0,1,13.125,0),new(1,0,0,-1,0,11.625)
    ];
    static OfdReader Draw(string path,AffineMatrix transform,byte alpha=128,double pageX=0,double pageY=0)
    {
        var d=new FixedDocumentBuilder(new("source-boundary138"),new(pageX,pageY,8,8));
        d.AddPage().AddPath(PathData.Parse(path),new(pageX,pageY,8,8),true,false,new(20,160,70),style:new(Transform:transform,LineWidth:1,Alpha:alpha){Cap="Butt",Join="Bevel"});
        return Open(d.BuildPackage());
    }
    static void Inverse()
    {
        // All operands are dyadic and exactly representable in decimal. This
        // oracle inverse-maps points; it does not reproduce the scan algorithm.
        foreach(var matrix in Matrices)foreach(var delta in new[]{-1m/65536,0,1m/65536})
        {
            var left=1.0625m+delta;var right=5.0625m+delta;
            using var r=Draw($"M {OfdXml.Number((double)left)} 3.0625 L {OfdXml.Number((double)right)} 3.0625",matrix,pageX:-2,pageY:-3);
            var actual=PageRasterizer.Render(r,1,8,8,0,StrokeBoundaryRule.SourceSpace);var a=(decimal)matrix.A;var b=(decimal)matrix.B;var c=(decimal)matrix.C;var d=(decimal)matrix.D;var det=a*d-b*c;
            Eq(true,actual.SequenceEqual(PageRasterizer.RenderAtPixelsPerMillimeter(r,1,1,0,StrokeBoundaryRule.SourceSpace)));
            for(var y=0;y<8;y++)for(var x=0;x<8;x++)
            {
                var count=0;
                for(var sy=0;sy<8;sy++)for(var sx=0;sx<8;sx++)
                {
                    var xx=(2*(x*8+sx)+1)/16m-(decimal)matrix.E;var yy=(2*(y*8+sy)+1)/16m-(decimal)matrix.F;
                    var u=(d*xx-c*yy)/det;var v=(-b*xx+a*yy)/det;
                    if(u>=left&&u<right&&v>=2.5625m&&v<3.5625m)count++;
                }
                var color=new[]{20,160,70};
                for(var k=0;k<3;k++)Eq((byte)((255*255*64-(255-color[k])*128*count+8160)/16320),actual[(y*8+x)*3+k]);
            }
        }
    }
    static void Union()
    {
        const string whole="M 1.0625 3.0625 L 6.0625 3.0625";
        foreach(var matrix in Matrices)
        {
            using var a=Draw(whole,matrix);var expected=PageRasterizer.Render(a,1,8,8,0,StrokeBoundaryRule.SourceSpace);
            foreach(var path in new[]{"M 6.0625 3.0625 L 1.0625 3.0625","M 1.0625 3.0625 L 3.0625 3.0625 L 6.0625 3.0625",whole+" "+whole})
            {using var b=Draw(path,matrix);Eq(true,expected.SequenceEqual(PageRasterizer.Render(b,1,8,8,0,StrokeBoundaryRule.SourceSpace)));}
        }
    }
    static void Collapsed()
    {
        foreach(var matrix in new AffineMatrix[]{new(0,0,0,0,4,4),new(1,0,1,0,0,3.0625),new(1,1,1,1,0,0)})
        {using var r=Draw("M 1.0625 3.0625 L 5.0625 3.0625",matrix);Eq(true,PageRasterizer.Render(r,1,8,8,0,StrokeBoundaryRule.SourceSpace).All(b=>b==255));}
        using var ordinary=Draw("M 1 1 L 5 1",AffineMatrix.Identity);
        Eq(true,PageRasterizer.Render(ordinary,1,8,8,default).SequenceEqual(PageRasterizer.RenderAtPixelsPerMillimeter(ordinary,1,1,default)));
        foreach(var render in new Func<byte[]>[]{()=>PageRasterizer.Render(ordinary,1,8,8,0,(StrokeBoundaryRule)123),()=>PageRasterizer.RenderAtPixelsPerMillimeter(ordinary,1,1,0,(StrokeBoundaryRule)123)})
        {try{_=render();}catch(ArgumentOutOfRangeException){continue;}throw new Exception("Invalid boundary convention was accepted.");}
    }
}
