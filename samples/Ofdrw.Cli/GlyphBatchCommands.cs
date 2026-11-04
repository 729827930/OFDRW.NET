using System.Text;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Writer;

internal static class GlyphBatchCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is not(3 or 4)||args.Length==4&&args[3]!="--nominal-control")throw new ArgumentException("create-glyph-batch <licensed-font> <new.ofd> [--nominal-control]");
        var nominal=args.Length==4;using var input=File.OpenRead(args[1]);var bytes=SfntFont.ReadBoundedBytes(input);var metrics=SfntFont.Load(bytes);
        ushort[] Gids(string text)=>text.EnumerateRunes().Select(r=>metrics.GetGlyphId(r.Value)is var gid&&gid!=0?gid:throw new NotSupportedException($"Explicit sample font has no glyph U+{r.Value:X}." )).ToArray();
        var d=new FixedDocumentBuilder(new("owned-batch-glyph158",Title:"显式字形映射"),new(0,0,100,80));var f=d.AddEmbeddedFont("Caller licensed CJK",bytes);
        var p=d.AddPage();var clip=ClipSet.Polygon(PathData.Parse("S 0 0 L 46 0 L 46 25 L 0 25 C"));
        p.AddText(nominal?"中文A":"ABC",new(10,10,75,25),f,7,y:14,advances:[12,13],style:new(Clips:clip));if(!nominal)p.SetLastTextGlyphTransforms([new(0,Gids("中文A"),3)]);
        p.AddText(nominal?"A文中B":"AABC",new(10,45,75,25),f,6,y:14,advances:[10,11,12]);if(!nominal)p.SetLastTextGlyphTransforms([new(1,Gids("文中B"),3)]);
        var template=d.AddTemplate("Mapped text",new(0,0,100,80));template.AddText(nominal?"中文":"AB",new(5,5,50,15),f,4,y:10,advances:[8]);if(!nominal)template.SetLastTextGlyphTransforms([new(0,Gids("中文"),2)]);
        var unit=d.AddComposite(50,20,b=>{b.AddText(nominal?"文A中":"ABC",new(0,0,50,20),f,5,y:12,advances:[10,11]);if(!nominal)b.SetLastTextGlyphTransforms([new(0,Gids("文A中"),3)]);});
        d.AddPage().UseTemplate(template.Id).AddComposite(unit,new(25,30,50,20)).AddBlock(b=>{b.AddOrientedText(nominal?"中文B":"ABC",new(10,55,75,20),f,5,90,x:8,y:12,advances:[10,12]);if(!nominal)b.SetLastTextGlyphTransforms([new(0,Gids("中文B"),3)]);});
        d.Write(args[2]);Console.WriteLine("Wrote explicit BMP glyph batches; source Unicode is preserved, not OCR or complex shaping.");return 0;
    }
}
