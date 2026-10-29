using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class TwentyFirstTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("minimal font free transparency control preserves native source over and a full rectangle clip",TransparencyControls)
    ];
    private static void TransparencyControls()
    {
        var data=PathData.Parse("M 0 0 L 100 0 L 100 100 L 0 100 C");var box=new Box(0,0,100,100);
        byte[]? plain=null;byte[] color=[240,100,20];byte[] backgroundSource=[10,20,30]; // Previous per-object rounded oracle is retained in increment36 evidence.
        foreach(var mode in new[]{"body","plain","clip"})
        {
            var d=new FixedDocumentBuilder(new("28c770c322324e689889b21588560811",Title:"Owned minimal vector transparency control",Author:"OFDRW.NET contributors",CreationDate:new(2026,10,28)),box);var page=d.AddPage();
            page.AddPath(data,box,stroke:false,fill:true,fillColor:new(10,20,30),style:new(Alpha:150));
            page.AddPath(PathData.Parse("M 0 0 L 100 33.37 L 0 100 C"),box,stroke:false,fill:true,fillColor:new(0,0,0));
            if(mode!="body")page.AddPath(data,box,stroke:false,fill:true,fillColor:new(240,100,20),style:new(Alpha:160,Clips:mode=="clip"?ClipSet.Polygon(data):null));
            var path=Path.Combine(ThirdTests.AssetDirectory,"render-alpha-"+mode+".ofd");d.BuildPackage().Write(path,overwrite:true);using var r=OfdReader.Open(path);var pixels=PageRasterizer.Render(r,1,320,320);
            // Exact rational triangle test at each of the64sample centers. No edge
            // lands on the lattice, so this oracle does not copy scanline tie rules.
            for(var y=0;y<320;y++)for(var x=0;x<320;x++)for(var channel=0;channel<3;channel++)
            {
                long sum=0;var baseNumerator=backgroundSource[channel]*150L+255*105L;
                for(var sy=0;sy<8;sy++)for(var sx=0;sx<8;sx++)
                {
                    var xx=2*(x*8+sx)+1;var yy=2*(y*8+sy)+1;
                    var inside=10000L*yy>3337L*xx&&6663L*xx+10000L*yy<51200000L;var sampleNumerator=inside?0:baseNumerator;
                    sum+=mode=="body"?sampleNumerator:color[channel]*160L*255+sampleNumerator*95;
                }
                var denominator=mode=="body"?255L:65025L;
                if(pixels[(y*320+x)*3+channel]!=(sum+denominator*32)/(denominator*64))throw new Exception("Native result differs from the independent exact rational triangle/source-over oracle.");
            }
            if(mode=="plain")plain=pixels;else if(mode=="clip"&&!plain!.SequenceEqual(pixels))throw new Exception("Full viewport changes native colors.");
            File.WriteAllBytes(Path.ChangeExtension(path,".pdf"),PdfExporter.Build(r));
        }
    }
}
