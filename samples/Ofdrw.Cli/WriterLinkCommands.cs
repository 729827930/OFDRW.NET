using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Writer;

internal static class WriterLinkCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length<3||args.Length>5||args.Skip(3).Any(a=>a is not("--body-only"or"--grouped"))||args.Skip(3).Distinct(StringComparer.Ordinal).Count()!=args.Length-3)throw new ArgumentException("create-writer-links <caller-licensed-font> <new.ofd> [--body-only] [--grouped]");
        using var input=File.OpenRead(args[1]);var bodyOnly=args.Contains("--body-only",StringComparer.Ordinal);var grouped=args.Contains("--grouped",StringComparer.Ordinal);
        var d=new FixedDocumentBuilder(new("0123456789ABCDEF0123456789ABCDEF",Title:"中文内部图元链接"),new(10,20,120,80));var font=d.AddEmbeddedFont("Caller-licensed CJK",SfntFont.ReadBoundedBytes(input));
        var first=d.AddPage();var second=d.AddPage().SetArea(new(new(5,7,80,90),new(10,12,60,70)));
        if(!bodyOnly)d.Navigation=new([new("章节",new(second.Id,DestinationKind.XYZ,20,30,1.5))]);
        void Link(FixedPageBuilder page,NavigationTarget target){page.SetLastObjectLink(target);if(bodyOnly)page.SetLastObjectLink(null);}
        OfdId image=default;
        if(grouped)
            image=d.AddRgbImage(2,1,[220,40,20,20,180,70]);
        if(grouped)
        {
            first.AddBlock(g=>
            {
                g.AddText("中文测试",new(20,28,100,20),font,8,y:12).SetLastObjectLink(new(Bookmark:"章节"));if(bodyOnly)g.SetLastObjectLink(null);
                g.AddBlock(n=>
                {
                    n.AddPath(PathData.Parse("S 0 0 L 30 0 L 30 10 L 0 10 C"),new(20,55,30,10),false,true,fillColor:new(20,90,180)).SetLastObjectLink(new(new(second.Id,DestinationKind.FitH,Top:30)));if(bodyOnly)n.SetLastObjectLink(null);
                    n.AddImage(image,new(65,55,20,10)).SetLastObjectLink(new(new(second.Id,DestinationKind.FitR,15,20){Right=50,Bottom=50}));if(bodyOnly)n.SetLastObjectLink(null);
                });
            });
            second.AddBlock(g=>{g.AddText("中文",new(15,20,50,20),font,8,y:12).SetLastObjectLink(new(new(first.Id)));if(bodyOnly)g.SetLastObjectLink(null);});
        }
        else
        {
            first.AddText("中文测试",new(20,28,100,20),font,8,y:12);Link(first,new(Bookmark:"章节"));
            first.AddPath(PathData.Parse("S 0 0 L 30 0 L 30 10 L 0 10 C"),new(20,55,30,10),false,true,fillColor:new(20,90,180));Link(first,new(new(second.Id,DestinationKind.FitH,Top:30)));
            image=d.AddRgbImage(2,1,[220,40,20,20,180,70]);first.AddImage(image,new(65,55,20,10));Link(first,new(new(second.Id,DestinationKind.FitR,15,20){Right=50,Bottom=50}));
            second.AddText("中文",new(15,20,50,20),font,8,y:12);Link(second,new(new(first.Id)));
        }
        d.Write(args[2]);Console.WriteLine(JsonSerializer.Serialize(new{scope="BOUNDED_WRITER_DEFAULT_BOUNDARY_INTERNAL_LINKS",pages=2,grouped,links=bodyOnly?0:4,externalActions=false,GUIValidated=false,signatureStatus="NOT_VERIFIED"}));return 0;
    }
}
