using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Writer;

internal static class WriterNavigationCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is not(3 or 4)||args.Length==4&&args[3]!="--body-only")throw new ArgumentException("create-navigation-sample <caller-licensed-font> <new.ofd> [--body-only]");
        using var input=File.OpenRead(args[1]);
        var document=new FixedDocumentBuilder(new("0123456789ABCDEF0123456789ABCDEF",Title:"中文内部导航"),new(10,20,120,80));
        var font=document.AddEmbeddedFont("Caller-licensed CJK",SfntFont.ReadBoundedBytes(input));
        var first=document.AddPage().AddText("中文测试",new(20,28,100,20),font,8,y:12);
        var second=document.AddPage().SetArea(new(new(5,7,80,90),new(10,12,60,70))).AddText("中文",new(15,20,60,20),font,8,y:12);
        if(args.Length==3)
        {
            var fit=new OfdDestination(first.Id);var xyz=new OfdDestination(second.Id,DestinationKind.XYZ,20,30,1.5);
            document.Navigation=new([new("简介",fit),new("章节",xyz)],
                [new("目录",children:[new("中文章节",new(Bookmark:"章节")),new("水平",new(new(first.Id,DestinationKind.FitH,Top:40))),new("垂直",new(new(second.Id,DestinationKind.FitV,Left:15))),new("区域",new(new(second.Id,DestinationKind.FitR,15,20){Right=50,Bottom=50}))],expanded:false),new("开始",new(fit))]);
        }
        document.Write(args[2]);Console.WriteLine(JsonSerializer.Serialize(new{scope="BOUNDED_WRITER_INTERNAL_NAVIGATION",pages=2,bookmarks=document.Navigation?.Bookmarks.Count??0,outlines=document.Navigation?.Outlines.Count??0,externalActions=false,GUIValidated=false}));return 0;
    }
}
