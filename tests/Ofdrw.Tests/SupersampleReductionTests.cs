using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class SupersampleReductionTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("Native fractional canvas quarter-turn retains all pixels with independently rounded half channels",Frozen),
        ("Native RGB reduction matches integer opacity reference across sample permutations and quarter turns",Permutations),
        ("Native compensated reduction retains explicit density duplication merge and original source bytes",Pipeline)
    ];
    static string Source=>Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples/documents/canvas-rotation/canvas-rotation.ofd"));
    static void Eq<T>(T x,T y){if(!Equals(x,y))throw new Exception($"Expected {x}, actual {y}");}
    static OfdReader Open(Ofdrw.Packaging.OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static void Save(string name,object value){Directory.CreateDirectory(ThirdTests.AssetDirectory);File.WriteAllText(Path.Combine(ThirdTests.AssetDirectory,name),JsonSerializer.Serialize(value,new JsonSerializerOptions{WriteIndented=true})+"\n");}
    static byte[] Turn(byte[] source,int w,int h)
    {var target=new byte[source.Length];for(var y=0;y<h;y++)for(var x=0;x<w;x++)for(var c=0;c<3;c++)target[(x*h+h-1-y)*3+c]=source[(y*w+x)*3+c];return target;}
    static void Frozen()
    {
        using var r=OfdReader.Open(Source);var first=PageRasterizer.Render(r,1,200,160);using var e=Open(new OfdEditor(r,modificationDate:new(2026,11,4)).DuplicatePage(1,3).RotatePage(3,90).Build());var actual=PageRasterizer.Render(e,3,160,200);var reference=Turn(first,200,160);var differences=actual.Zip(reference,(a,b)=>Math.Abs(a-b)).ToArray();
        Directory.CreateDirectory(ThirdTests.AssetDirectory);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"reduction-original.png"),PngEncoder.EncodeRgb(200,160,first));File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"reduction-quarter-turn.png"),PngEncoder.EncodeRgb(160,200,actual));
        Save("reduction-quarter-turn.json",new{differentChannels=differences.Count(v=>v!=0),maxChannelError=differences.Max(),tolerance=0,originalRedAt97x71=first[(71*200+97)*3],originalRedAt108x80=first[(80*200+108)*3]});
        Eq(true,actual.SequenceEqual(reference));Eq((byte)158,first[(71*200+97)*3]);Eq((byte)158,first[(80*200+108)*3]);
    }
    static readonly int[] Background=[240,245,250];static readonly int[] Foreground=[0,60,140];
    static byte Expected(int background,int foreground,int count,byte colorAlpha,byte objectAlpha)
    {const long denominator=65025L*64;var numerator=background*denominator+(foreground-background)*(long)colorAlpha*objectAlpha*count;return checked((byte)((2*numerator+denominator)/(2*denominator)));}
    static void Permutations()
    {
        var random=new Random(184);var d=new FixedDocumentBuilder(new("reduction184-masks"),new(0,0,8,8));var matrices=new[]{AffineMatrix.Identity,new AffineMatrix(0,1,-1,0,8,0),new(-1,0,0,-1,8,8),new(0,-1,1,0,0,8)};var expected=new List<byte[]>();var descriptions=new List<object>();
        foreach(var alpha in new(byte Color,byte Object)[]{(255,165),(200,128),(127,64)})for(var sample=0;sample<8;sample++)
        {
            var count=alpha.Object==165?34:sample*8;var order=Enumerable.Range(0,64).ToArray();random.Shuffle(order);var selected=order.Take(count).ToArray();var commands=new List<PathCommand>();
            foreach(var cell in selected){var x=cell%8;var y=cell/8;commands.AddRange([new("M",x,y),new("L",x+1,y),new("L",x+1,y+1),new("L",x,y+1),new("C")]);}
            foreach(var m in matrices)
            {
                var page=d.AddPage();page.AddPath(PathData.Parse("M 0 0 L 8 0 L 8 8 L 0 8 C"),new(0,0,8,8),false,true,fillColor:new(240,245,250));
                if(commands.Count!=0)page.AddPath(new(commands),new(0,0,8,8),false,true,fillColor:new(0,60,140,alpha.Color),style:new(Transform:m,Alpha:alpha.Object));
                expected.Add(Enumerable.Range(0,3).Select(c=>Expected(Background[c],Foreground[c],count,alpha.Color,alpha.Object)).ToArray());descriptions.Add(new{count,alpha.Color,alpha.Object,selected,transform=m.ToString()});
            }
        }
        using var r=Open(d.BuildPackage());var rows=new List<object>();var failures=0;
        for(var page=1;page<=expected.Count;page++){var actual=PageRasterizer.Render(r,page,1,1);var passed=actual.SequenceEqual(expected[page-1]);if(!passed)failures++;rows.Add(new{page,description=descriptions[page-1],actual=actual.Select(v=>(int)v),expected=expected[page-1].Select(v=>(int)v),passed});}
        Save("reduction-permutations.json",new{cases=rows.Count,failures,tolerance=0,rows});Eq(0,failures);
    }
    static void Pipeline()
    {
        var original=File.ReadAllBytes(Source);using var r=OfdReader.Open(Source);var first=PageRasterizer.Render(r,1,200,160);Eq(true,first.SequenceEqual(PageRasterizer.RenderAtPixelsPerMillimeter(r,1,2)));
        using var e=Open(new OfdEditor(r,modificationDate:new(2026,11,4)).DuplicatePage(1,3).Build());using var merged=Open(OfdMerger.Build([new(r),new(e)]));Eq(5,merged.GetPageCount());Eq(true,first.SequenceEqual(PageRasterizer.Render(merged,3,200,160)));Eq(true,original.SequenceEqual(File.ReadAllBytes(Source)));
    }
}
